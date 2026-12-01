using BarChip.Common.Serialization;
using BarChip.Flow.Actions;
using BarChip.Flow.Export;
using BarChip.Flow.Metadata;
using BarChip.Flow.Operation;
using BarChip.Flow.Preflight;
using BarChip.Flow.Runtime;
using BarChip.Hardware.Abstractions;
using System.Windows.Threading;
using BarChip.Common.Models;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Services.Operation;
using BarChip.View.Services.Plots;
using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;
using FlowEngine;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
   private readonly Dictionary<Guid, RunJob> _jobs = new();
   /// <summary>
   /// 初始化 RunJob 实例。
   /// </summary>
   /// <param name="key">用于查找或绑定的键。</param>
   /// <param name="stations">工位集合。</param>
   private sealed class RunJob(Guid key, OperationStationViewModel[] stations)
   {
      /// <summary>
      /// 用于查找或绑定的键。
      /// </summary>
      public Guid Key { get; } = key;
      /// <summary>
      /// 工位集合。
      /// </summary>
      public OperationStationViewModel[] Stations { get; } = stations;
      /// <summary>
      /// 取消状态。
      /// </summary>
      public CancellationTokenSource Cancellation { get; } = new();
      /// <summary>
      /// 运行中的流程执行器。
      /// </summary>
      public Dictionary<Guid, ProcessRunner<OperationRunData>> Runners { get; } = new();
      public ProcessExecutionControl? PreflightControl { get; set; }
      /// <summary>
      /// 当前参与运行的 Bar 集合。
      /// </summary>
      public Dictionary<Guid, OperationBarViewModel> ActiveBars { get; } = new();
      public volatile bool Paused;
      public TaskCompletionSource<bool>? ResumeSignal;
      /// <summary>
      /// 等待操作完成的任务。
      /// </summary>
      public Task Completion { get; set; } = Task.CompletedTask;
   }
   /// <summary>
   /// 初始化 Callback 实例。
   /// </summary>
   /// <param name="callback">执行回调。</param>
   private sealed class Callback<T>(Action<T> callback) : IProgress<T>
   {
      /// <summary>
      /// 报告执行进度并更新运行状态。
      /// </summary>
      /// <param name="value">待处理的值。</param>
      public void Report(T value) => callback(value);
   }
   /// <summary>
   /// 初始化 RunLogger 实例。
   /// </summary>
   /// <param name="callback">执行回调。</param>
   private sealed class RunLogger(Action<FlowLogEntry> callback) : IFlowLogger
   {
      /// <summary>
      /// 记录一条运行日志。
      /// </summary>
      /// <param name="entry">当前条目。</param>
      public void Log(FlowLogEntry entry) => callback(entry);
   }
   /// <summary>
   /// 等待当前生产任务退出运行状态。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   internal Task WhenIdleAsync() => Task.WhenAll(_jobs.Values.Select(j => j.Completion));
   /// <summary>
   /// 获取选中、可启动的 Bar；已结束的阶段再次开始时创建新轮次。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <param name="includeQueued">是否包含尚未执行的请求。</param>
   /// <returns>符合本次执行条件的 Bar集合。</returns>
   private IEnumerable<OperationBarViewModel> PendingBars(OperationStationViewModel station, bool includeQueued = false) => Bars.Where(bar =>
      IsBarIncludedInSelection(bar) && bar.IsLoaded && bar.Mode == Settings?.Mode && !bar.Stages.Any(stage =>
         stage.StationId == station.Id && !IsStartable(stage.State) && !(includeQueued && stage.State == OperationState.Queued)));
   private static bool IsStartable(OperationState state) => state is OperationState.Idle or OperationState.Completed
      or OperationState.EndedEarly or OperationState.Interrupted or OperationState.Failed;
   /// <summary>
   /// 判断当前选择和设备状态是否允许开始测试。
   /// </summary>
   /// <returns>当前选择和设备状态是否允许开始测试的判断结果。</returns>
   private bool CanStart() => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && HasValidMagazineSelection && !_savingSettings && !_switchingModel && !_context.IsSavingRunStructure && Stations.Count > 0 && (IsIndependent
      ? Stations.Any(CanStartStation) : !IsBusy && Bars.Any(b => IsBarIncludedInSelection(b) && CanSelectBar(b) && IsStartable(b.State)));
   /// <summary>
   /// 判断指定工位是否允许开始测试。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>指定工位是否允许开始测试的判断结果。</returns>
   internal bool CanStartStation(OperationStationViewModel station) => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && HasValidMagazineSelection && !_savingSettings && !_switchingModel && !_context.IsSavingRunStructure && IsIndependent
      && Stations.Contains(station) && !_jobs.ContainsKey(station.Id) && PendingBars(station).Any();
   /// <summary>
   /// 判断指定工位任务是否允许暂停。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>指定工位任务是否允许暂停的判断结果。</returns>
   internal bool CanPauseStation(OperationStationViewModel station) => IsIndependent
      && _jobs.TryGetValue(station.Id, out var job) && !job.Paused && !job.Cancellation.IsCancellationRequested;
   /// <summary>
   /// 判断指定工位任务是否允许恢复。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>指定工位任务是否允许恢复的判断结果。</returns>
   internal bool CanResumeStation(OperationStationViewModel station) => IsIndependent
      && _jobs.TryGetValue(station.Id, out var job) && job.Paused && !job.Cancellation.IsCancellationRequested;
   /// <summary>
   /// 判断指定工位任务是否允许停止。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>指定工位任务是否允许停止的判断结果。</returns>
   internal bool CanStopStation(OperationStationViewModel station) => IsIndependent
      && _jobs.TryGetValue(station.Id, out var job) && !job.Cancellation.IsCancellationRequested;
   /// <summary>
   /// 判断当前任务是否允许暂停。
   /// </summary>
   /// <returns>当前任务是否允许暂停的判断结果。</returns>
   private bool CanPause() => _jobs.Values.Any(j => !j.Paused && !j.Cancellation.IsCancellationRequested);
   /// <summary>
   /// 判断当前任务是否允许恢复。
   /// </summary>
   /// <returns>当前任务是否允许恢复的判断结果。</returns>
   private bool CanResume() => _jobs.Values.Any(j => j.Paused && !j.Cancellation.IsCancellationRequested);
   /// <summary>
   /// 判断当前任务是否允许停止。
   /// </summary>
   /// <returns>当前任务是否允许停止的判断结果。</returns>
   private bool CanStop() => _jobs.Values.Any(j => !j.Cancellation.IsCancellationRequested);

   /// <summary>
   /// 启动当前选择的生产测试。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanStart), AllowConcurrentExecutions = true)]
   private async Task StartAsync()
   {
      if (IsIndependent) await Task.WhenAll(Stations.Where(CanStartStation).ToArray().Select(StartStationAsync));
      else if (CanStart()) await StartJobAsync(Guid.Empty, Stations.ToArray(), Bars.Where(b => IsBarIncludedInSelection(b) && CanSelectBar(b) && IsStartable(b.State)).ToArray());
   }
   /// <summary>
   /// 启动指定工位的测试。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   internal Task StartStationAsync(OperationStationViewModel station) => CanStartStation(station)
      ? StartJobAsync(station.Id, new[] { station }, PendingBars(station).ToArray())
      : Task.CompletedTask;

   /// <summary>
   /// 校验输入并启动一次生产运行任务。
   /// </summary>
   /// <param name="key">用于查找或绑定的键。</param>
   /// <param name="stations">工位集合。</param>
   /// <param name="bars">Bar 记录集合。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   private async Task StartJobAsync(Guid key, OperationStationViewModel[] stations, OperationBarViewModel[] bars)
   {
      if (RunCoordinator.Shared.IsStopping || _context.IsSavingRunStructure) return;
      var materialController = key == Guid.Empty ? _lineMaterial.Controller : null;
      if (key == Guid.Empty && materialController is null)
      {
         var lang = Language.LangService.Instance;
         Message = lang.GetValue("UiLineMaterialControllerMissing");
         AddLog(lang.GetValue("UiRun"), Message);
         return;
      }
      // 快照在 UI 线程捕获；锁定范围后在后台校验、执行，避免脚本编译阻塞首页。
      ProcessCondition common;
      FlowSignalSession session;
      StationCondition[] snapshots;
      Dictionary<Guid, (PlotTypeLibrary Library, ActionCatalog Catalog)> plotConfiguration;
      BarChip.Common.Models.Csv.CsvFileInfo csvFileInfo;
      try
      {
         common = _context.CaptureRuntimeCondition(useSavedChipCount: true);
         // 编辑器试运行使用草稿，正式启动只执行最近一次成功写入计划的图。
         common.PreflightFlow = _context.CaptureSavedPreflight();
         session = EnsureSignalSession(common, stations.Select(s => s.Id).ToArray());
         foreach (var station in stations) session.CreateScope(station.Id);
         var enabled = common.EnabledStations.ToDictionary(station => station.Id);
         snapshots = stations.Select(station => enabled[station.Id]).ToArray();
         csvFileInfo = CaptureCsvFileInfo(common);
         // 图片导出的选图名称、样式和追溯记录使用同一次捕获的工位曲线库。
         plotConfiguration = snapshots.ToDictionary(snapshot => snapshot.Id, snapshot =>
         {
            var plotService = _context.GetPlotTypes(snapshot.Id);
            return (plotService.Snapshot(), plotService.ActionCatalog);
         });
      }
      catch (Exception ex)
      {
         Serilog.Log.Error(ex, "准备测试配置失败");
         Message = ex is FlowConfigurationException
            ? ex.Message : Language.LangService.Instance.GetValue("UiCannotPrepareTest");
         return;
      }
      var job = new RunJob(key, stations);
      using var registration = RunCoordinator.Shared.Register(() => Cancel(job));
      var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      job.Completion = completion.Task;
      // 范围全工位共用，只预占本任务的工位阶段；其它独立工位仍可执行同一批孔位。
      _jobs.Add(key, job);
      var queuedStates = new Dictionary<OperationBarStageViewModel, OperationState>();
      var addedStages = new HashSet<OperationBarStageViewModel>();
      foreach (var bar in bars)
      {
         var stageStations = bar.Stages.Count == 0 ? Stations.AsEnumerable() : stations;
         foreach (var station in stageStations.Where(station => bar.Stages.All(stage => stage.StationId != station.Id)))
         {
            var stage = new OperationBarStageViewModel(station.Id, station.Name);
            bar.Stages.Add(stage);
            addedStages.Add(stage);
         }
         foreach (var stage in bar.Stages.Where(s => stations.Any(station => station.Id == s.StationId)))
         {
            queuedStates[stage] = stage.State;
            stage.State = OperationState.Queued;
         }
         bar.RefreshTotals();
      }
      foreach (var station in stations) { station.State = OperationState.Queued; station.CurrentStep = Language.LangService.Instance.GetValue("UiPreparingFlow"); }
      NotifyState(); Message = "";
      try
      {
         // 同一次任务的预检、各工位及生产记录共用这份机台设置。
         common.MachineTestSettings = await _context.MachineTestSettingsStore.ReadAsync(job.Cancellation.Token);
         var configurationJson = Newtonsoft.Json.JsonConvert.SerializeObject(new
         {
            Conditions = common,
            common.MachineTestSettings,
            Plots = plotConfiguration.ToDictionary(pair => pair.Key, pair => pair.Value.Library)
         }, ConfigurationJson.CreateSettings());
         var usesCsv = snapshots.Any(s => s.FlowConfiguration!.Nodes.Any(n => n.IsEnabled()
            && n.GetActionId() == CsvExportAction.Id && n.Mode == BarChip.Flow.Configuration.FlowExecutionMode.BuiltIn));
         var csvTemplate = usesCsv
            ? await LoadCsvTemplateAsync(common, snapshots.Select(station => station.Id).ToHashSet(), job.Cancellation.Token)
            : null;
         var execution = await _execution.GetAsync().WaitAsync(job.Cancellation.Token);
         // 所有工位的参数均在任何设备动作和记录重置之前验证；各根 Bar 创建运行数据时再独立深复制。
         await Task.Run(() =>
         {
            foreach (var snapshot in snapshots)
            {
               execution.Validate(snapshot, job.Cancellation.Token);
               snapshot.Validate();
            }
         }, job.Cancellation.Token);
         // 模拟标识取决于动作实现，不能由界面开关把模拟结果标成真实生产。
         var simulation = snapshots.Any(s => execution.UsesDemonstration(s));
         var stationIds = stations.Select(s => s.Id).ToArray();
         if (materialController is not null) session.ValidateSequential(stationIds);
         job.Cancellation.Token.ThrowIfCancellationRequested();
         var language = Language.LangService.Instance;
         var preflightName = language.GetValue("TsvMenuPreflight");
         foreach (var station in stations) station.CurrentStep = preflightName;
         var preflightLogger = new RunLogger(entry =>
         {
            Serilog.Log.Write(entry.Level == FlowLogLevel.Error ? Serilog.Events.LogEventLevel.Error :
               entry.Level == FlowLogLevel.Warning ? Serilog.Events.LogEventLevel.Warning : Serilog.Events.LogEventLevel.Information,
               entry.Exception, "生产启动预检 {JobKey}: {Message}", key, entry.Message);
            QueueLog(preflightName, entry.Message);
         });
         var preflightData = new ProductionPreflightData(snapshots);
         var preflight = await Task.Run(() => execution.CreatePreflightRunner(common.PreflightFlow, preflightName, common,
            preflightLogger, job.Cancellation.Token), job.Cancellation.Token);
         if (job.Paused && job.ResumeSignal is { } resume) await resume.Task.WaitAsync(job.Cancellation.Token);
         job.PreflightControl = preflight.Control;
         preflight.Control.StateChanged += (_, state) =>
         {
            if (state == FlowExecutionState.Running && job.Paused) TryControl(preflight.Control, true);
         };
         var preflightResult = await Task.Run(() => preflight.RunAsync(preflightData, job.Cancellation.Token), job.Cancellation.Token);
         job.PreflightControl = null;
         job.Cancellation.Token.ThrowIfCancellationRequested();
         if (preflightResult.State != FlowExecutionState.Completed)
         {
            var reason = preflightResult.EndReason ?? preflightResult.Error?.GetBaseException().Message
               ?? language.GetValue("UiTrialRunFailed");
            Message = language.Format("UiPreflightBlocked0", language.TranslateMessage(reason));
            AddLog(preflightName, Message);
            return;
         }
         // 流程校验通过后再展开轮次和点位，沿用原有的参数错误提示。
         var chartImageTargets = snapshots.ToDictionary(snapshot => snapshot.Id, snapshot =>
         {
            var (library, catalog) = plotConfiguration[snapshot.Id];
            return OperationChartInstances.CreateTargets(snapshot, library.Types, catalog);
         });
         var orderedBars = bars.OrderBy(bar => bar.SlotNumber).ToArray();
         if (materialController is null)
         {
            foreach (var bar in orderedBars) await RunBarAsync(bar, null, job.Cancellation.Token);
         }
         else
         {
            var line = new ProductionLineScheduler(materialController, stationIds, WaitIfPausedAsync);
            try { await line.RunAsync(orderedBars, RunBarAsync, job.Cancellation.Token); }
            catch (Exception ex) when (!job.Cancellation.IsCancellationRequested)
            {
               foreach (var station in stations) session.Invalidate(station.Id, ex.GetBaseException().Message);
               throw;
            }
         }

         async Task WaitIfPausedAsync(CancellationToken token)
         {
            while (job.Paused && job.ResumeSignal is { } signal) await signal.Task.WaitAsync(token);
         }

         async Task RunBarAsync(OperationBarViewModel bar, ProductionLineScheduler.BarRoute? route, CancellationToken token)
         {
            token.ThrowIfCancellationRequested();
            var run = ProductionRun.Create(bar.Id, bar.Name, bar.ChipCount, stations.Select(s => new TestRunStation { StationId = s.Id, StationName = s.Name }),
               configurationJson, csvFileInfo.Tester, simulation, bar.LatestRunIds.GetValueOrDefault(key), independent: key != Guid.Empty);
            using var roundLog = Serilog.Context.LogContext.PushProperty("TestRunId", run.Id);
            run.SlotNumber = bar.SlotNumber;
            await _resultStore.BeginAsync(run);
            bar.LatestRunIds[key] = run.Id;
            // 一次整线复测先清空全部参与工位的显示记录，不能借用上一轮结果。
            foreach (var chip in bar.Chips)
               foreach (var station in stations) chip.Records.Remove(station.Id);
            if (key == Guid.Empty)
            {
               bar.CurrentRunId = run.Id;
               var stages = stations.Select(station => bar.Stages.Single(stage => stage.StationId == station.Id)).ToArray();
               if (!bar.Stages.SequenceEqual(stages))
               {
                  bar.Stages.Clear();
                  foreach (var stage in stages) bar.Stages.Add(stage);
               }
               foreach (var stage in stages) { stage.CompletedChips = 0; stage.EndCompleted = false; }
            }
            var exportRequested = false;
            var endedEarly = false;
            try
            {
               if (route is null) await RunStationAsync(0);
               else await route.RunAsync(new LineMaterial(bar.Id, run.Id, bar.Box, bar.SlotNumber), RunStationAsync, token);

               async Task RunStationAsync(int i)
               {
                  var station = stations[i]; var stage = bar.Stages.Single(s => s.StationId == station.Id);
                  using var stationLog = Serilog.Context.LogContext.PushProperty("StationId", station.Id);
                  var started = false;
                  DispatcherTimer? curveTimer = null;
                  OperationRunData? previewData = null;
                  long curveVersion = -1;
                  void RefreshPreview()
                  {
                     if (previewData?.CaptureCurveUpdate(ref curveVersion) is not { } update) return;
                     station.ApplyChartPreview(update, update.ChipNumber <= station.LastCompletedChipNumber);
                     if (DetailTab == 1) RefreshCharts();
                  }
                  var pendingMeasurements = System.Threading.Channels.Channel.CreateBounded<OperationChipMeasurement>(32);
                  void DrainMeasurements()
                  {
                     var changed = false;
                     while (pendingMeasurements.Reader.TryRead(out var measurement))
                     { RecordMeasurement(station, bar, stage, measurement, false); changed = true; }
                     if (!changed) return;
                     bar.RefreshTotals(); RefreshResults();
                     if (DetailTab != 0) RefreshCharts();
                     NotifyState();
                  }
                  try
                  {
                     await WaitIfPausedAsync(token);
                     token.ThrowIfCancellationRequested();
                     // 仅在该阶段真正开始时重置最新结果；历史记录与其它独立工位保持原样。
                     stage.CompletedChips = 0; stage.EndCompleted = false;
                     _stationYield[station.Id] = (0, 0);
                     foreach (var chip in bar.Chips) chip.Records.Remove(station.Id);
                     started = true; stage.State = station.State = OperationState.Running;
                     bar.RefreshTotals();
                     station.LastCompletedChipNumber = 0;
                     station.PreviewBarId = bar.Id;
                     station.ResetChartPreview();
                     station.SetChartConfigurationSnapshot(true);
                     job.ActiveBars[station.Id] = bar; NotifyState();
                     var data = new OperationRunData(station.Id, bar.Id, bar.Name, bar.SlotNumber, bar.ChipCount,
                        PointSourceCatalogue.Capture(snapshots[i]), snapshots[i])
                     {
                        TestRunId = run.Id, StationName = station.Name, Operator = run.Operator,
                        ChartImageExporter = new OperationChartImageExporter(plotConfiguration[station.Id].Library.Types),
                        ChartImageTargets = chartImageTargets[station.Id],
                        Product = common.OperationCondition.Product, Batch = common.OperationCondition.Batch, Wafer = common.OperationCondition.Wafer
                     };
                     previewData = data;
                     var latestStep = "";
                     var stepQueued = 0;
                     var progress = new Callback<FlowNodeRunProgress>(p =>
                     {
                        if (p.State is FlowNodeRunState.Completed or FlowNodeRunState.Failed or FlowNodeRunState.Cancelled or FlowNodeRunState.Skipped or FlowNodeRunState.ConditionNotMet)
                           Serilog.Log.ForContext("NodeId", p.NodeId).Information(
                              "轮次 {TestRunId} 工位 {StationId} 节点 {NodeName} 状态 {State} 耗时 {ElapsedMs} 错误 {Error}",
                              run.Id, station.Id, p.Name, p.State, p.Elapsed.TotalMilliseconds, p.Error);
                        if (p.State is not (FlowNodeRunState.Running or FlowNodeRunState.Waiting)) return;
                        Volatile.Write(ref latestStep, p.Name);
                        if (Interlocked.Exchange(ref stepQueued, 1) != 0) return;
                        _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                        {
                           Interlocked.Exchange(ref stepQueued, 0);
                           if (job.ActiveBars.GetValueOrDefault(station.Id) == bar && station.State is OperationState.Running or OperationState.Paused)
                              station.CurrentStep = Volatile.Read(ref latestStep);
                        }));
                     });
                     var logger = new RunLogger(entry =>
                     {
                        Serilog.Log.Write(entry.Level == FlowLogLevel.Error ? Serilog.Events.LogEventLevel.Error :
                           entry.Level == FlowLogLevel.Warning ? Serilog.Events.LogEventLevel.Warning : Serilog.Events.LogEventLevel.Information,
                           entry.Exception, "轮次 {TestRunId} 工位 {StationId}: {Message}", run.Id, station.Id, entry.Message);
                        QueueLog(station.Name, entry.Message);
                     });
                     var records = new Callback<OperationChipMeasurement>(_ => { });
                     async Task Commit(OperationChipMeasurement m)
                     {
                        await _resultStore.CommitAsync(m.Result).ConfigureAwait(false);
                        await pendingMeasurements.Writer.WriteAsync(m).ConfigureAwait(false);
                     }
                     var scope = session.CreateScope(station.Id);
                     var runner = await Task.Run(() => execution.CreateRunner(snapshots[i], common, progress, logger, records,
                        token, scope, Commit));
                     job.Runners[station.Id] = runner;
                     // 采集端只累积点，UI 每 100 ms 取一次有变化的快照，避免每点复制数组或排队刷新。
                     // 定时器与本次工位/Bar 运行同生共灭，没有跨 Chip、跨任务滞留的预览回调。
                     curveTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
                     curveTimer.Tick += (_, _) =>
                     {
                        DrainMeasurements();
                        // 预览只更新当前工位图表，不新增完成记录，也不影响良率。
                        RefreshPreview();
                     };
                     curveTimer.Start();
                     runner.Control.StateChanged += (_, state) =>
                     {
                        if (state == FlowExecutionState.Running && job.Paused) TryControl(runner.Control, true);
                     };
                     var result = await Task.Run(() => runner.RunAsync(data, token));
                     DrainMeasurements();
                     if (result.State == FlowExecutionState.Cancelled) throw new OperationCanceledException(token);
                     if (result.State == FlowExecutionState.EndedEarly)
                     {
                        endedEarly = true;
                        stage.State = station.State = OperationState.EndedEarly; stage.EndCompleted = true;
                        station.CurrentStep = result.EndReason ?? "提前结束";
                        AddLog(station.Name, $"本根 Bar 提前结束：{station.CurrentStep}");
                        return;
                     }
                     if (result.State != FlowExecutionState.Completed) throw result.Error ?? new InvalidOperationException(Language.LangService.Instance.GetValue("UiFlowExecutionFailed"));
                     exportRequested |= data.DeferredCsvNodeId.HasValue;
                     stage.State = station.State = OperationState.Completed; stage.EndCompleted = true;
                     station.CurrentStep = Language.LangService.Instance.GetValue("UiEndHandlerCompleted");
                  }
                  catch
                  {
                     if (started || key == Guid.Empty && bar.Stages.Any(s => s.State == OperationState.Completed))
                     {
                        stage.State = station.State = token.IsCancellationRequested ? OperationState.Interrupted : OperationState.Failed;
                        station.CurrentStep = token.IsCancellationRequested ? Language.LangService.Instance.GetValue("UiStopped") : Language.LangService.Instance.GetValue("UiExecutionFailed");
                     }
                     if (route is null && started && !token.IsCancellationRequested)
                        session.Invalidate(station.Id, Language.LangService.Instance.GetValue("UiFlowExecutionFailed"));
                     throw;
                  }
                  finally
                  {
                     DrainMeasurements();
                     curveTimer?.Stop();
                     // 动作可能在两个 Tick 之间结束或失败，最后一帧也必须反映对应图表的状态。
                     RefreshPreview();
                     job.Runners.Remove(station.Id); job.ActiveBars.Remove(station.Id);
                  }
               }
               await _resultStore.FinishAsync(run, endedEarly ? BarTestRunState.Interrupted : BarTestRunState.Completed);
               if (!endedEarly && exportRequested && csvTemplate is not null)
               {
                  try
                  {
                     var csvAction = new CsvExportAction(_csvExporter, _resultStore);
                     var path = await csvAction.ExportRoundAsync(run, csvTemplate, csvFileInfo, token);
                     AddLog("CSV", path);
                  }
                  catch (CsvReportServerCopyException ex)
                  {
                     Message = Language.LangService.Instance.Format("DataStorageServerCopyFailed0", ex.LocalPath);
                     Serilog.Log.Error(ex, "轮次 {TestRunId} 的 CSV 服务器副本保存失败", run.Id);
                     AddLog("CSV", Message);
                  }
                  catch (Exception ex)
                  {
                     Message = Language.LangService.Instance.GetValue("UiMeasurementCsvExportFailed");
                     Serilog.Log.Error(ex, "轮次 {TestRunId} 导出失败", run.Id);
                     AddLog("CSV", Message);
                  }
               }
            }
            catch
            {
               if (run.State == BarTestRunState.Running)
               {
                  var interrupted = token.IsCancellationRequested;
                  if (route is not null && !bar.Stages.Any(s => s.State is OperationState.Failed or OperationState.Interrupted))
                  {
                     // 搬运或等待接料时没有 Runner，仍要把故障记到本根 Bar。
                     var stage = bar.Stages.FirstOrDefault(s => s.State == OperationState.Queued) ?? bar.Stages[^1];
                     stage.State = interrupted ? OperationState.Interrupted : OperationState.Failed;
                  }
                  await _resultStore.FinishAsync(run, interrupted ? BarTestRunState.Interrupted : BarTestRunState.Failed);
               }
               throw;
            }
            finally
            {
               bar.RefreshTotals(); NotifyState();
               OnSessionResultsChanged();
            }
         }
      }
      catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested) { }
      catch (Exception ex)
      {
         Serilog.Log.Error(ex, "测试执行失败");
         Message = ex is FlowConfigurationException || materialController is not null
            ? Language.LangService.Instance.TranslateMessage(ex.Message)
            : Language.LangService.Instance.GetValue("UiTestRunFailed");
         AddLog(Language.LangService.Instance.GetValue("UiRun"), Message);
      }
      finally
      {
         foreach (var bar in bars)
         {
            foreach (var stage in bar.Stages.Where(s => s.State == OperationState.Queued && stations.Any(station => station.Id == s.StationId)))
               stage.State = queuedStates[stage];
            foreach (var stage in bar.Stages.Where(s => s.State == OperationState.Idle && addedStages.Contains(s) && queuedStates.ContainsKey(s)).ToArray())
               bar.Stages.Remove(stage);
            if (bar.Stages.All(s => s.State == OperationState.Idle)) bar.Stages.Clear();
            bar.RefreshTotals();
         }
         foreach (var station in stations.Where(s => s.State is OperationState.Queued or OperationState.Paused or OperationState.Stopping))
         { station.State = OperationState.Idle; station.CurrentStep = ""; }
         _jobs.Remove(key); job.Cancellation.Dispose(); NotifyState();
         foreach (var station in stations) station.SetChartConfigurationSnapshot(false);
         if (!IsBusy && _configurationPending) OnPlotTypesChanged();
         RefreshCharts();
         completion.TrySetResult(true);
      }
   }
   /// <summary>
   /// 记录一颗芯片的测量结果并刷新统计。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <param name="bar">Bar 记录。</param>
   /// <param name="stage">当前工位阶段。</param>
   /// <param name="measurement">测量结果。</param>
   private void RecordMeasurement(OperationStationViewModel station, OperationBarViewModel bar, OperationBarStageViewModel stage,
      OperationChipMeasurement measurement, bool refresh = true)
   {
      station.CompleteChartPreview(measurement);
      var row = new OperationResultRowViewModel(station, bar, measurement);
      _records.Add(row);
      if (_records.Count > 200) _records.RemoveRange(0, _records.Count - 200);
      bar.Chips[measurement.ChipNumber - 1].Records[station.Id] = row;
      stage.CompletedChips++; station.LastCompletedChipNumber = measurement.ChipNumber; station.RecordCount++;
      var counts = _stationYield.GetValueOrDefault(station.Id);
      if (measurement.Passed.HasValue) counts.Judged++;
      if (measurement.Passed == true) counts.Ok++;
      _stationYield[station.Id] = counts;
      station.Yield = counts.Judged == 0 ? "—" : $"{100d * counts.Ok / counts.Judged:F1}%";
      if (refresh)
      {
         bar.RefreshTotals(); RefreshResults();
         if (DetailTab != 0) RefreshCharts();
         NotifyState();
      }
   }
   /// <summary>
   /// 添加运行日志。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <param name="message">提示或日志消息。</param>
   private void AddLog(string station, string message)
   {
      Logs.Insert(0, new(DateTimeOffset.Now, station, message));
      while (Logs.Count > 500) Logs.RemoveAt(Logs.Count - 1);
   }
   private readonly Dictionary<Guid, (int Judged, int Ok)> _stationYield = new();
   private readonly System.Collections.Concurrent.ConcurrentQueue<(string Station, string Message)> _pendingLogs = new();
   private int _logFlushQueued;
   private void QueueLog(string station, string message)
   {
      _pendingLogs.Enqueue((station, message));
      while (_pendingLogs.Count > 500) _pendingLogs.TryDequeue(out _);
      if (Interlocked.Exchange(ref _logFlushQueued, 1) != 0) return;
      _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
      {
         Interlocked.Exchange(ref _logFlushQueued, 0);
         while (_pendingLogs.TryDequeue(out var item)) AddLog(item.Station, item.Message);
      }));
   }
   /// <summary>
   /// 尝试取得当前运行任务的控制器。
   /// </summary>
   /// <param name="control">流程控制器。</param>
   /// <param name="pause">暂停。</param>
   private static void TryControl(ProcessExecutionControl control, bool pause)
   {
      try
      {
         if (pause && control.State == FlowExecutionState.Running) control.Pause();
         else if (!pause && control.State == FlowExecutionState.Paused) control.Resume();
      }
      catch (InvalidOperationException) when (control.State is FlowExecutionState.Completed or FlowExecutionState.EndedEarly or FlowExecutionState.Cancelled or FlowExecutionState.Failed) { }
   }
   /// <summary>
   /// 更新任务的暂停状态。
   /// </summary>
   /// <param name="job">生产任务。</param>
   /// <param name="paused">是否进入暂停状态。</param>
   private void SetPaused(RunJob job, bool paused)
   {
      if (job.Cancellation.IsCancellationRequested || job.Paused == paused) return;
      job.Paused = paused;
      if (paused) job.ResumeSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
      else job.ResumeSignal?.TrySetResult(true);
      if (job.PreflightControl is { } preflight) TryControl(preflight, paused);
      foreach (var pair in job.Runners) TryControl(pair.Value.Control, paused);
      foreach (var station in job.Stations.Where(s => !job.ActiveBars.ContainsKey(s.Id)
         && s.State is OperationState.Queued or OperationState.Paused))
         station.State = paused ? OperationState.Paused : OperationState.Queued;
      foreach (var pair in job.ActiveBars)
      {
         var state = paused ? OperationState.Paused : OperationState.Running;
         pair.Value.Stages.Single(s => s.StationId == pair.Key).State = state;
         var station = job.Stations.Single(s => s.Id == pair.Key); station.State = state;
         pair.Value.RefreshTotals();
      }
      NotifyState();
   }
   /// <summary>
   /// 取消当前操作。
   /// </summary>
   /// <param name="job">生产任务。</param>
   private void Cancel(RunJob job, bool invalidate = true)
   {
      if (job.Cancellation.IsCancellationRequested) return;
      job.Cancellation.Cancel(); job.ResumeSignal?.TrySetResult(true);
      foreach (var pair in job.Runners) pair.Value.Control.Stop();
      foreach (var station in job.Stations.Where(s => s.IsBusy)) station.State = OperationState.Stopping;
      foreach (var pair in job.ActiveBars)
      {
         var stage = pair.Value.Stages.Single(s => s.StationId == pair.Key);
         // 协作故障会同时取消源任务；已记录的失败状态不能被“停止中”覆盖。
         if (stage.State is OperationState.Running or OperationState.Paused or OperationState.Queued)
            stage.State = OperationState.Stopping;
         pair.Value.RefreshTotals();
      }
      if (invalidate && _signalSession is { } session)
         foreach (var station in job.Stations) session.Invalidate(station.Id, $"{station.Name} 已停止。");
      NotifyState();
   }
   /// <summary>
   /// 请求暂停当前运行任务。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanPause))] private void Pause() { foreach (var j in _jobs.Values) SetPaused(j, true); }
   /// <summary>
   /// 恢复当前已暂停的任务。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanResume))] private void Resume() { foreach (var j in _jobs.Values) SetPaused(j, false); }
   /// <summary>
   /// 请求停止当前运行任务。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanStop))] private void Stop() { foreach (var j in _jobs.Values) Cancel(j); }
   /// <summary>
   /// 请求暂停指定工位的运行任务。
   /// </summary>
   /// <param name="s">当前处理的条目。</param>
   internal void PauseStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) SetPaused(j, true); }
   /// <summary>
   /// 恢复指定工位的暂停任务。
   /// </summary>
   /// <param name="s">当前处理的条目。</param>
   internal void ResumeStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) SetPaused(j, false); }
   /// <summary>
   /// 请求停止指定工位的运行任务。
   /// </summary>
   /// <param name="s">当前处理的条目。</param>
   internal void StopStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) Cancel(j); }
}
