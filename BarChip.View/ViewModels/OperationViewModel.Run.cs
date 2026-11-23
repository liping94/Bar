using BarChip.Common.Serialization;
using BarChip.Flow.Operation;
using BarChip.Flow.Runtime;
using System.Windows.Threading;
using BarChip.Common.Models;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Enums;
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
   /// 获取本次任务中尚待执行的 Bar。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <param name="includeQueued">是否包含尚未执行的请求。</param>
   /// <returns>符合本次执行条件的 Bar集合。</returns>
   private IEnumerable<OperationBarViewModel> PendingBars(OperationStationViewModel station, bool includeQueued = false) => Bars.Where(bar =>
      bar.IsSelected && bar.IsLoaded && bar.Mode == Settings?.Mode && (bar.Stages.Count == 0 || bar.Stages.Any(stage =>
         stage.StationId == station.Id && (stage.State == OperationState.Idle || includeQueued && stage.State == OperationState.Queued))));
   /// <summary>
   /// 判断当前选择和设备状态是否允许开始测试。
   /// </summary>
   /// <returns>当前选择和设备状态是否允许开始测试的判断结果。</returns>
   private bool CanStart() => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && !_savingSettings && !_switchingModel && Stations.Count > 0 && (IsIndependent
      ? Stations.Any(CanStartStation) : !IsBusy && Bars.Any(b => b.IsSelected && CanSelectBar(b) && b.State == OperationState.Idle));
   /// <summary>
   /// 判断指定工位是否允许开始测试。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>指定工位是否允许开始测试的判断结果。</returns>
   internal bool CanStartStation(OperationStationViewModel station) => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && !_savingSettings && !_switchingModel && IsIndependent
      && Stations.Contains(station) && !_jobs.ContainsKey(station.Id) && PendingBars(station).Any();
   /// <summary>
   /// 获取当前选择中可参与复测的 Bar。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>符合本次执行条件的 Bar集合。</returns>
   private IEnumerable<OperationBarViewModel> RetestBars(OperationStationViewModel? station = null) => Bars.Where(bar =>
      bar.IsSelected && bar.IsLoaded && bar.Mode == Settings?.Mode && bar.Stages.Any(stage =>
         (station is null || stage.StationId == station.Id)
         && stage.State is OperationState.Completed or OperationState.EndedEarly or OperationState.Interrupted or OperationState.Failed));
   /// <summary>
   /// 判断当前选择是否允许整线复测。
   /// </summary>
   /// <returns>当前选择是否允许整线复测的判断结果。</returns>
   private bool CanRetest() => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && !_savingSettings && !_switchingModel && !IsBusy && Stations.Count > 0 && RetestBars().Any();
   /// <summary>
   /// 判断指定工位是否允许复测。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>指定工位是否允许复测的判断结果。</returns>
   internal bool CanRetestStation(OperationStationViewModel station) => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && !_savingSettings && !_switchingModel && IsIndependent
      && Stations.Contains(station) && !_jobs.ContainsKey(station.Id) && RetestBars(station).Any();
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
      else if (CanStart()) await StartJobAsync(Guid.Empty, Stations.ToArray(), Bars.Where(b => b.IsSelected && CanSelectBar(b) && b.State == OperationState.Idle).ToArray());
   }
   /// <summary>
   /// 启动当前选择的整线复测。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanRetest))]
   private async Task RetestAsync()
   {
      if (!CanRetest()) return;
      if (IsIndependent) await Task.WhenAll(Stations.Where(CanRetestStation).ToArray().Select(RetestStationAsync));
      else await StartJobAsync(Guid.Empty, Stations.ToArray(), RetestBars().ToArray());
   }
   /// <summary>
   /// 启动指定工位的复测。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   internal Task RetestStationAsync(OperationStationViewModel station) => CanRetestStation(station)
      ? StartJobAsync(station.Id, new[] { station }, RetestBars(station).ToArray())
      : Task.CompletedTask;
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
      if (RunCoordinator.Shared.IsStopping) return;
      // 快照在 UI 线程捕获；锁定范围后在后台校验、执行，避免脚本编译阻塞首页。
      ProcessCondition common;
      FlowSignalSession session;
      StationCondition[] snapshots;
      BarChip.Common.Models.Csv.CsvFileInfo csvFileInfo;
      string configurationJson;
      try
      {
         common = ConfigurationSnapshot.Capture(_context.Condition!);
         session = EnsureSignalSession(common);
         foreach (var station in stations) session.CreateScope(station.Id);
         snapshots = stations.Select(s => common.StationConditions.Single(c => c.Id == s.Id)).ToArray();
         csvFileInfo = CaptureCsvFileInfo(common);
         configurationJson = Newtonsoft.Json.JsonConvert.SerializeObject(new
         {
            Conditions = common,
            Plots = stations.ToDictionary(s => s.Id, s => _context.GetPlotTypes(s.Id).Snapshot())
         }, ConfigurationJson.CreateSettings());
      }
      catch (Exception ex) { Message = ex.GetBaseException().Message; return; }
      var job = new RunJob(key, stations);
      using var registration = RunCoordinator.Shared.Register(() => Cancel(job));
      var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      job.Completion = completion.Task;
      // 范围全工位共用，只预占本任务的工位阶段；其它独立工位仍可执行同一批孔位。
      _jobs.Add(key, job);
      var queuedStates = new Dictionary<OperationBarStageViewModel, OperationState>();
      foreach (var bar in bars)
      {
         if (bar.Stages.Count == 0)
            foreach (var station in Stations) bar.Stages.Add(new(station.Id, station.Name));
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
         var usesCsv = snapshots.Any(s => s.FlowConfiguration!.Nodes.Any(n => n.IsEnabled()
            && n.GetActionId() == BarChip.Flow.Actions.CsvExportAction.Id && n.Mode == BarChip.Flow.Configuration.FlowExecutionMode.BuiltIn));
         var csvTemplate = usesCsv ? await LoadCsvTemplateAsync(common, job.Cancellation.Token) : null;
         var execution = await _execution.GetAsync().WaitAsync(job.Cancellation.Token);
         await Task.Run(() => { foreach (var snapshot in snapshots) execution.Validate(snapshot, job.Cancellation.Token, common.OperationCondition.Simulation); });
         if (!IsIndependent) session.ValidateSequential(stations.Select(s => s.Id).ToArray());
         job.Cancellation.Token.ThrowIfCancellationRequested();
         // 模式控制整根 Bar 的工位流程。依次模式整根走完所有工位后才领取下一根；
         // 独立模式每个 job 只有一个工位，使用同一份孔位范围，各自保存阶段和测量记录。
         foreach (var bar in bars.OrderBy(b => b.SlotNumber)) await RunBarAsync(bar);

         async Task RunBarAsync(OperationBarViewModel bar)
         {
            var run = ProductionRun.Create(bar.Id, bar.Name, bar.ChipCount, stations.Select(s => new TestRunStation { StationId = s.Id, StationName = s.Name }),
               configurationJson, csvFileInfo.Tester, common.OperationCondition.Simulation, bar.LatestRunIds.GetValueOrDefault(key));
            using var roundLog = Serilog.Context.LogContext.PushProperty("TestRunId", run.Id);
            run.SlotNumber = bar.SlotNumber;
            run.CsvTemplateJson = csvTemplate is null ? null : FileOperation.Csv.CsvDocumentJson.Serialize(csvTemplate);
            run.CsvFileJson = Newtonsoft.Json.JsonConvert.SerializeObject(csvFileInfo with { BarId = bar.Name, BarName = bar.Name });
            await _resultStore.BeginAsync(run);
            bar.LatestRunIds[key] = run.Id;
            // 一次整线复测先清空全部参与工位的显示记录，不能借用上一轮结果。
            foreach (var chip in bar.Chips)
               foreach (var station in stations) chip.Records.Remove(station.Id);
            if (!IsIndependent) bar.CurrentRunId = run.Id;
            var exportRequested = false;
            var endedEarly = false;
            try
            {
               for (var i = 0; i < stations.Length; i++)
               {
                  var station = stations[i]; var stage = bar.Stages.Single(s => s.StationId == station.Id);
                  using var stationLog = Serilog.Context.LogContext.PushProperty("StationId", station.Id);
                  var started = false;
                  DispatcherTimer? curveTimer = null;
                  var pendingMeasurements = System.Threading.Channels.Channel.CreateBounded<OperationChipMeasurement>(32);
                  void DrainMeasurements()
                  {
                     var changed = false;
                     while (pendingMeasurements.Reader.TryRead(out var measurement))
                     { RecordMeasurement(station, bar, stage, common, measurement, false); changed = true; }
                     if (!changed) return;
                     bar.RefreshTotals(); RefreshResults();
                     if (DetailTab != 0) RefreshCharts();
                     NotifyState();
                  }
                  try
                  {
                     if (job.Paused && job.ResumeSignal is { } signal) await signal.Task.WaitAsync(job.Cancellation.Token);
                     job.Cancellation.Token.ThrowIfCancellationRequested();
                     // 仅在该阶段真正开始时重置最新结果；历史记录与其它独立工位保持原样。
                     stage.CompletedChips = 0; stage.EndCompleted = false;
                     _stationYield[station.Id] = (0, 0);
                     foreach (var chip in bar.Chips) chip.Records.Remove(station.Id);
                     started = true; stage.State = station.State = OperationState.Running;
                     bar.RefreshTotals();
                     station.BarText = Language.LangService.Instance.Format("UiSlot01", bar.SlotLabel, bar.Name);
                     station.ChipCount = bar.ChipCount; station.ChipNumber = 0;
                     foreach (var chart in station.Charts)
                     {
                        chart.Series = Array.Empty<OperationCurveSeries>();
                        chart.IsMeasurementComplete = false;
                        chart.HistoricalConfiguration = chart.ConfigurationSnapshot?.Snapshot();
                     }
                     job.ActiveBars[station.Id] = bar; NotifyState();
                     var data = new OperationRunData(station.Id, bar.Id, bar.Name, bar.SlotNumber, bar.ChipCount,
                        PointSourceCatalogue.Capture(snapshots[i]))
                     {
                        TestRunId = run.Id, StationName = station.Name, Operator = run.Operator,
                        Product = common.OperationCondition.Product, Batch = common.OperationCondition.Batch, Wafer = common.OperationCondition.Wafer
                     };
                     var latestStep = "";
                     var stepQueued = 0;
                     var progress = new Callback<FlowNodeRunProgress>(p =>
                     {
                        if (p.State is FlowNodeRunState.Completed or FlowNodeRunState.Failed or FlowNodeRunState.Cancelled or FlowNodeRunState.Skipped)
                           Serilog.Log.Information("轮次 {TestRunId} 工位 {StationId} 节点 {NodeId} 状态 {State} 耗时 {ElapsedMs} 错误 {Error}",
                              run.Id, station.Id, p.NodeId, p.State, p.Elapsed.TotalMilliseconds, p.Error);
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
                        await _resultStore.CommitAsync(m).ConfigureAwait(false);
                        await pendingMeasurements.Writer.WriteAsync(m).ConfigureAwait(false);
                     }
                     var scope = session.CreateScope(station.Id);
                     var runner = await Task.Run(() => execution.CreateRunner(snapshots[i], common, progress, logger, records,
                        job.Cancellation.Token, scope, common.OperationCondition.Simulation, Commit));
                     job.Runners[station.Id] = runner;
                     // 采集端只累积点，UI 每 100 ms 取一次有变化的快照，避免每点复制数组或排队刷新。
                     // 定时器与本次工位/Bar 运行同生共灭，没有跨 Chip、跨任务滞留的预览回调。
                     long curveVersion = -1;
                     curveTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
                     curveTimer.Tick += (_, _) =>
                     {
                        DrainMeasurements();
                        if (job.Cancellation.IsCancellationRequested || data.CaptureCurveUpdate(ref curveVersion) is not { } update) return;
                        foreach (var chart in station.Charts)
                        {
                           chart.Series = update.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>();
                           chart.IsMeasurementComplete = update.ChipNumber <= station.ChipNumber;
                        }
                        // 历史页继续显示选中的完成记录，预览不新增记录，也不影响良率。
                        if (DetailTab == 2) RefreshCharts();
                     };
                     curveTimer.Start();
                     runner.Control.StateChanged += (_, state) =>
                     {
                        if (state == FlowExecutionState.Running && job.Paused) TryControl(runner.Control, true);
                     };
                     var result = await Task.Run(() => runner.RunAsync(data, job.Cancellation.Token));
                     DrainMeasurements();
                     if (result.State == FlowExecutionState.Cancelled) throw new OperationCanceledException(job.Cancellation.Token);
                     if (result.State == FlowExecutionState.EndedEarly)
                     {
                        endedEarly = true;
                        stage.State = station.State = OperationState.EndedEarly; stage.EndCompleted = true;
                        station.CurrentStep = result.EndReason ?? "提前结束";
                        AddLog(station.Name, $"本根 Bar 提前结束：{station.CurrentStep}");
                        continue;
                     }
                     if (result.State != FlowExecutionState.Completed) throw result.Error ?? new InvalidOperationException(Language.LangService.Instance.GetValue("UiFlowExecutionFailed"));
                     exportRequested |= data.DeferredCsvNodeId.HasValue;
                     stage.State = station.State = OperationState.Completed; stage.EndCompleted = true;
                     station.CurrentStep = Language.LangService.Instance.GetValue("UiEndHandlerCompleted");
                  }
                  catch (Exception ex)
                  {
                     if (started || key == Guid.Empty && bar.Stages.Any(s => s.State == OperationState.Completed))
                     {
                        stage.State = station.State = job.Cancellation.IsCancellationRequested ? OperationState.Interrupted : OperationState.Failed;
                        station.CurrentStep = job.Cancellation.IsCancellationRequested ? Language.LangService.Instance.GetValue("UiStopped") : Language.LangService.Instance.GetValue("UiExecutionFailed");
                     }
                     if (started && !job.Cancellation.IsCancellationRequested)
                        session.Invalidate(station.Id, ex.GetBaseException().Message);
                     throw;
                  }
                  finally
                  {
                     DrainMeasurements();
                     curveTimer?.Stop();
                     job.Runners.Remove(station.Id); job.ActiveBars.Remove(station.Id);
                  }
               }
               run.ExportRequested = exportRequested;
               await _resultStore.FinishAsync(run, endedEarly ? "Interrupted" : "Completed");
               if (!endedEarly && exportRequested && csvTemplate is not null)
               {
                  try { AddLog("CSV", await _resultStore.RetryExportAsync(run.Id, job.Cancellation.Token)); }
                  catch (Exception ex)
                  {
                     Message = $"测量已完成，CSV 导出失败，可从历史记录重试：{ex.GetBaseException().Message}";
                     Serilog.Log.Error(ex, "轮次 {TestRunId} 导出失败", run.Id);
                     AddLog("CSV", Message);
                  }
               }
            }
            catch
            {
               if (run.State == "Running") await _resultStore.FinishAsync(run, job.Cancellation.IsCancellationRequested ? "Interrupted" : "Failed");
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
         Message = ex.GetBaseException().Message;
         AddLog(Language.LangService.Instance.GetValue("UiRun"), Message);
      }
      finally
      {
         foreach (var bar in bars)
         {
            foreach (var stage in bar.Stages.Where(s => s.State == OperationState.Queued && stations.Any(station => station.Id == s.StationId)))
               stage.State = queuedStates[stage];
            if (bar.Stages.All(s => s.State == OperationState.Idle)) bar.Stages.Clear();
            bar.RefreshTotals();
         }
         foreach (var station in stations.Where(s => s.State is OperationState.Queued or OperationState.Paused or OperationState.Stopping))
         { station.State = OperationState.Idle; station.CurrentStep = ""; }
         _jobs.Remove(key); job.Cancellation.Dispose(); NotifyState();
         foreach (var station in stations)
            foreach (var chart in station.Charts) chart.HistoricalConfiguration = null;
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
   /// <param name="common">每行输出的公共字段键。</param>
   /// <param name="measurement">测量结果。</param>
   private void RecordMeasurement(OperationStationViewModel station, OperationBarViewModel bar, OperationBarStageViewModel stage,
      ProcessCondition common, OperationChipMeasurement measurement, bool refresh = true)
   {
      foreach (var chart in station.Charts) chart.IsMeasurementComplete = true;
      var row = new OperationResultRowViewModel(DateTimeOffset.Now, station.Id, station.Name, bar, measurement.ChipNumber,
         bar.Mode, common.OperationCondition.Product, common.OperationCondition.Batch, common.OperationCondition.Wafer,
         measurement, station.Charts.Select(c => c.Copy()).ToArray());
      // 曲线已经持久化，记录列表只保留元数据，查看时读取一颗的原始曲线。
      row = row with { Measurement = measurement with { Curves = new Dictionary<string, IReadOnlyList<OperationCurveSeries>>() },
         Charts = row.Charts.Select(c => { c.Series = Array.Empty<OperationCurveSeries>(); return c; }).ToArray() };
      _records.Add(row);
      if (_records.Count > 200) _records.RemoveRange(0, _records.Count - 200);
      bar.Chips[measurement.ChipNumber - 1].Records[station.Id] = row;
      stage.CompletedChips++; station.ChipNumber = measurement.ChipNumber; station.RecordCount++;
      var counts = _stationYield.GetValueOrDefault(station.Id);
      if (measurement.Passed.HasValue) counts.Judged++;
      if (measurement.Passed == true) counts.Ok++;
      _stationYield[station.Id] = counts;
      station.Yield = counts.Judged == 0 ? "—" : $"{100d * counts.Ok / counts.Judged:F1}%";
      foreach (var chart in station.Charts) chart.Series = measurement.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>();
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
