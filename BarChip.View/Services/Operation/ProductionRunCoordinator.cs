using System.Threading.Channels;
using System.Windows.Threading;
using BarChip.Common.Models;
using BarChip.Common.Models.Csv;
using BarChip.Common.Serialization;
using BarChip.Flow.Actions;
using BarChip.Flow.Configuration;
using BarChip.Flow.Export;
using BarChip.Flow.Metadata;
using BarChip.Flow.Operation;
using BarChip.Flow.Preflight;
using BarChip.Flow.Runtime;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Plots;
using BarChip.View.ViewModels;
using BarChip.View.ViewModels.Operation;
using FileOperation.Csv;
using FlowEngine;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Services.Operation;

/// <summary>
/// 向生产运行协调器暴露的最小宿主界面状态与回调契约。
/// </summary>
internal interface IOperationRunHost
{
    Dispatcher UiDispatcher { get; }
    IReadOnlyList<OperationStationViewModel> AllStations { get; }
    int DetailTab { get; }
    bool RecordSimulation { get; }
    bool IsConfigurationPending { get; }
    void SetMessage(string message);
    void AddLog(string station, string message);
    void QueueLog(string station, string message);
    void ResetStationYield(Guid stationId);
    void RecordMeasurement(OperationStationViewModel station, OperationBarViewModel bar,
        OperationBarStageViewModel stage, OperationChipMeasurement measurement, bool refresh);
    void RefreshResults();
    void RefreshCharts();
    void OnPlotTypesChanged();
    void NotifyState();
    void OnSessionResultsChanged();
    void BeginRoundCurves(IReadOnlyList<OperationStationViewModel> stations,
        IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, PlotTypeDefinition>> stationPlotConfigs, bool clearAll);
    void OnJobFinished(IReadOnlyList<OperationStationViewModel> stations, OperationBarViewModel? lastBar, int lastChipNumber);
    CsvFileInfo CaptureCsvFileInfo(ProcessCondition common);
    Task<CsvDocumentTemplate> LoadCsvTemplateAsync(ProcessCondition common,
        IReadOnlySet<Guid> participatingStations, CancellationToken cancellationToken);
}

/// <summary>
/// 统一管理生产任务调度（<c>RunJob</c> 生命周期、暂停/恢复/停止、曲线预览节流）与跨工位信号协作会话。
/// </summary>
internal sealed class ProductionRunCoordinator(
    AppContext context,
    IOperationExecutionFactory executionFactory,
    LineMaterialService lineMaterial,
    ProductionResultStore resultStore,
    IOperationRunHost host)
{
    private readonly Dictionary<Guid, RunJob> _jobs = new();
    private FlowSignalSession? _signalSession;
    private Guid? _coordinationModelId;
    private string? _coordinationSignature;
    private readonly HashSet<Guid> _coordinationStations = new();
    private Action<IReadOnlyCollection<Guid>, string>? _signalInvalidated;

    private sealed class RunJob(Guid key, OperationStationViewModel[] stations, bool manual)
    {
        public Guid Key { get; } = key;
        public OperationStationViewModel[] Stations { get; } = stations;
        public bool IsManual { get; } = manual;
        public CancellationTokenSource Cancellation { get; } = new();
        public Dictionary<Guid, ProcessRunner<OperationRunData>> Runners { get; } = new();
        public ProcessExecutionControl? PreflightControl { get; set; }
        public Dictionary<Guid, OperationBarViewModel> ActiveBars { get; } = new();
        public volatile bool Paused;
        public TaskCompletionSource<bool>? ResumeSignal;
        public Task Completion { get; set; } = Task.CompletedTask;
    }

    private sealed class Callback<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }

    private sealed class RunLogger(Action<FlowLogEntry> callback) : IFlowLogger
    {
        public void Log(FlowLogEntry entry) => callback(entry);
    }

    public bool IsBusy => _jobs.Count > 0;
    public bool IsStationRunning(Guid stationId) => _jobs.ContainsKey(stationId) || _jobs.ContainsKey(Guid.Empty);
    public bool CanPauseAll() => _jobs.Values.Any(j => !j.Paused && !j.Cancellation.IsCancellationRequested);
    public bool CanResumeAll() => _jobs.Values.Any(j => j.Paused && !j.Cancellation.IsCancellationRequested);
    public bool CanStopAll() => _jobs.Values.Any(j => !j.Cancellation.IsCancellationRequested);

    public bool CanPauseStation(Guid stationId)
        => _jobs.TryGetValue(stationId, out var job) && job.IsManual && !job.Paused && !job.Cancellation.IsCancellationRequested;

    public bool CanResumeStation(Guid stationId)
        => _jobs.TryGetValue(stationId, out var job) && job.IsManual && job.Paused && !job.Cancellation.IsCancellationRequested;

    public bool CanStopStation(Guid stationId)
        => _jobs.TryGetValue(stationId, out var job) && job.IsManual && !job.Cancellation.IsCancellationRequested;

    public Task WhenIdleAsync() => Task.WhenAll(_jobs.Values.Select(j => j.Completion));

    public void PauseAll() { foreach (var job in _jobs.Values) SetPaused(job, true); }
    public void ResumeAll() { foreach (var job in _jobs.Values) SetPaused(job, false); }
    public void StopAll() { foreach (var job in _jobs.Values) Cancel(job); }

    public void PauseStation(Guid stationId) { if (CanPauseStation(stationId)) SetPaused(_jobs[stationId], true); }
    public void ResumeStation(Guid stationId) { if (CanResumeStation(stationId)) SetPaused(_jobs[stationId], false); }
    public void StopStation(Guid stationId) { if (CanStopStation(stationId)) Cancel(_jobs[stationId]); }

    public void Shutdown()
    {
        foreach (var job in _jobs.Values)
        {
            job.Cancellation.Cancel();
            job.ResumeSignal?.TrySetResult(true);
            foreach (var runner in job.Runners.Values) runner.Control.Stop();
        }
        DisposeSignalSession();
    }

    public async Task StartJobAsync(Guid key, OperationStationViewModel[] stations, OperationBarViewModel[] bars,
        ManualTestRequest? manualTest = null)
    {
        if (RunCoordinator.Shared.IsStopping || context.IsSavingRunStructure) return;
        var materialController = key == Guid.Empty ? lineMaterial.Controller : null;
        if (key == Guid.Empty && materialController is null)
        {
            var lang = LangService.Instance;
            var msg = lang.GetValue("UiLineMaterialControllerMissing");
            host.SetMessage(msg);
            host.AddLog(lang.GetValue("UiRun"), msg);
            return;
        }

        // 所选记录类别随任务冻结，供本任务的每根 Bar 使用。
        var simulation = manualTest is not null || host.RecordSimulation;
        // 快照在 UI 线程捕获；锁定范围后在后台校验、执行，避免脚本编译阻塞首页。
        ProcessCondition common;
        FlowSignalSession? session;
        StationCondition[] snapshots;
        Dictionary<Guid, (PlotTypeLibrary Library, ActionCatalog Catalog)> plotConfiguration;
        CsvFileInfo csvFileInfo;
        try
        {
            common = context.CaptureRuntimeCondition(useSavedChipCount: true);
            // 编辑器试运行使用草稿，正式启动只执行最近一次成功写入计划的图。
            common.PreflightFlow = context.CaptureSavedPreflight();
            session = manualTest is null
                ? EnsureSignalSession(common, stations.Select(s => s.Id).ToArray())
                : null;
            if (session is not null)
                foreach (var station in stations) session.CreateScope(station.Id);
            var enabled = common.EnabledStations.ToDictionary(station => station.Id);
            snapshots = stations.Select(station => enabled[station.Id]).ToArray();
            csvFileInfo = host.CaptureCsvFileInfo(common);
            // 图片导出的选图名称、样式和追溯记录使用同一次捕获的工位曲线库。
            plotConfiguration = snapshots.ToDictionary(snapshot => snapshot.Id, snapshot =>
            {
                var plotService = context.GetPlotTypes(snapshot.Id);
                return (plotService.Snapshot(), plotService.ActionCatalog);
            });
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "准备测试配置失败");
            host.SetMessage(ex is FlowConfigurationException
                ? ex.Message : LangService.Instance.GetValue("UiCannotPrepareTest"));
            return;
        }

        var job = new RunJob(key, stations, manualTest is not null);
        using var registration = RunCoordinator.Shared.Register(() => Cancel(job));
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        job.Completion = completion.Task;
        // 范围全工位共用，只预占本任务的工位阶段；其它独立工位仍可执行同一批孔位。
        _jobs.Add(key, job);
        var queuedStates = new Dictionary<OperationBarStageViewModel, OperationState>();
        var addedStages = new HashSet<OperationBarStageViewModel>();
        foreach (var bar in bars)
        {
            var stageStations = bar.Stages.Count == 0 ? host.AllStations : stations;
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
        foreach (var station in stations)
        {
            station.State = OperationState.Queued;
            station.CurrentStep = LangService.Instance.GetValue("UiPreparingFlow");
        }
        host.NotifyState();
        host.SetMessage("");
        OperationBarViewModel? lastCompletedBar = null;
        var lastCompletedChip = 0;

        try
        {
            // 同一次任务的预检、各工位及生产记录共用这份机台设置。
            common.MachineTestSettings = await context.MachineTestSettingsStore.ReadAsync(job.Cancellation.Token);
            common.DataStorageSettings = await context.DataStorage.ReadAsync(job.Cancellation.Token);
            var execution = await executionFactory.GetAsync().WaitAsync(job.Cancellation.Token);
            // 预检前为每个工位准备一次点位和判定计划，后续各根 Bar 直接复用。
            var stationPlans = await Task.Run(() => snapshots
                .ToDictionary(snapshot => snapshot.Id, snapshot => execution.PrepareStation(snapshot, job.Cancellation.Token,
                    executionFilter: manualTest?.ExecutionFilter,
                    evaluateAutomaticGrades: manualTest?.Mode != ManualTestMode.SingleChip)),
                job.Cancellation.Token);
            var configurationJson = JsonConvert.SerializeObject(new
            {
                Conditions = common,
                common.MachineTestSettings,
                ManualTest = manualTest is null ? null : new
                {
                    manualTest.BarNo,
                    manualTest.Mode,
                    manualTest.ChipNumber
                },
                Plots = plotConfiguration.ToDictionary(pair => pair.Key, pair => pair.Value.Library)
            }, ConfigurationJson.CreateSettings());
            var usesCsv = snapshots.Any(s => s.FlowConfiguration!.Nodes.Any(n => n.IsEnabled()
                && (manualTest?.ExecutionFilter.ShouldExecute(n) ?? true)
                && n.GetActionId() == CsvExportAction.Id && n.Mode == FlowExecutionMode.BuiltIn));
            var csvTemplate = usesCsv
                ? await host.LoadCsvTemplateAsync(common, snapshots.Select(station => station.Id).ToHashSet(), job.Cancellation.Token)
                : null;
            var stationIds = stations.Select(s => s.Id).ToArray();
            if (materialController is not null) session!.ValidateSequential(stationIds);
            job.Cancellation.Token.ThrowIfCancellationRequested();

            var language = LangService.Instance;
            var preflightName = language.GetValue("TsvMenuPreflight");
            foreach (var station in stations) station.CurrentStep = preflightName;
            var preflightLogger = new RunLogger(entry =>
            {
                Serilog.Log.Write(entry.Level == FlowLogLevel.Error ? Serilog.Events.LogEventLevel.Error :
                    entry.Level == FlowLogLevel.Warning ? Serilog.Events.LogEventLevel.Warning : Serilog.Events.LogEventLevel.Information,
                    entry.Exception, "生产启动预检 {JobKey}: {Message}", key, entry.Message);
                host.QueueLog(preflightName, entry.Message);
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
                var msg = language.Format("UiPreflightBlocked0", language.TranslateMessage(reason));
                host.SetMessage(msg);
                host.AddLog(preflightName, msg);
                return;
            }

            // 流程校验通过后再展开轮次和点位，沿用原有的参数错误提示。
            var frozenStationPlotConfigs = snapshots.ToDictionary(
                snapshot => snapshot.Id,
                snapshot => (IReadOnlyDictionary<string, PlotTypeDefinition>)plotConfiguration[snapshot.Id].Library.Types
                    .ToDictionary(type => type.ConfigId, type => type.Snapshot(), StringComparer.Ordinal));
            host.BeginRoundCurves(stations, frozenStationPlotConfigs, clearAll: key == Guid.Empty);
            var chartImageTargets = snapshots.ToDictionary(snapshot => snapshot.Id, snapshot =>
            {
                var (library, catalog) = plotConfiguration[snapshot.Id];
                return OperationChartInstances.CreateTargets(snapshot, library.Types, catalog, stationPlans[snapshot.Id].Points);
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
                    foreach (var station in stations) session?.Invalidate(station.Id, ex.GetBaseException().Message);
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
                    configurationJson, csvFileInfo.Tester, simulation, independent: key != Guid.Empty,
                    expectedChipNumbers: manualTest?.Mode == ManualTestMode.SingleChip ? [manualTest.ChipNumber] : null);
                using var roundLog = Serilog.Context.LogContext.PushProperty("TestRunId", run.Id);
                run.SlotNumber = bar.SlotNumber;
                await resultStore.BeginAsync(run);
                // 新轮次成功登记后才切换显示模式，并重置参与工位的显示结果。
                bar.Mode = key == Guid.Empty ? OperationMode.Sequential : OperationMode.Independent;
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

                var deferredActions = new List<DeferredBarActionRequest>();
                var endedEarly = false;
                try
                {
                    if (route is null) await RunStationAsync(0);
                    else await route.RunAsync(new LineMaterial(bar.Id, run.Id, bar.Box, bar.SlotNumber)
                    {
                        MagazinePosition = bar.MagazinePosition
                    }, RunStationAsync, token);

                    async Task RunStationAsync(int i)
                    {
                        var station = stations[i];
                        var stage = bar.Stages.Single(s => s.StationId == station.Id);
                        using var stationLog = Serilog.Context.LogContext.PushProperty("StationId", station.Id);
                        var started = false;
                        DispatcherTimer? curveTimer = null;
                        OperationRunData? previewData = null;
                        long curveVersion = -1;
                        void RefreshPreview()
                        {
                            if (previewData?.CaptureCurveUpdate(ref curveVersion) is not { } update) return;
                            station.ApplyChartPreview(update, update.ChipNumber <= station.LastCompletedChipNumber);
                            if (host.DetailTab == 1) host.RefreshCharts();
                        }
                        var pendingMeasurements = Channel.CreateBounded<OperationChipMeasurement>(32);
                        void DrainMeasurements()
                        {
                            var changed = false;
                            while (pendingMeasurements.Reader.TryRead(out var measurement))
                            {
                                host.RecordMeasurement(station, bar, stage, measurement, false);
                                lastCompletedBar = bar;
                                lastCompletedChip = measurement.ChipNumber;
                                changed = true;
                            }
                            if (!changed) return;
                            bar.RefreshTotals();
                            host.RefreshResults();
                            if (host.DetailTab != 0) host.RefreshCharts();
                            host.NotifyState();
                        }
                        try
                        {
                            await WaitIfPausedAsync(token);
                            token.ThrowIfCancellationRequested();
                            // 仅在该阶段真正开始时重置最新结果；历史记录与其它独立工位保持原样。
                            stage.CompletedChips = 0; stage.EndCompleted = false;
                            host.ResetStationYield(station.Id);
                            foreach (var chip in bar.Chips) chip.Records.Remove(station.Id);
                            started = true; stage.State = station.State = OperationState.Running;
                            bar.RefreshTotals();
                            station.LastCompletedChipNumber = 0;
                            station.PreviewBarId = bar.Id;
                            station.ResetChartPreview();
                            station.SetChartConfigurationSnapshot(true);
                            job.ActiveBars[station.Id] = bar;
                            host.NotifyState();
                            var data = new OperationRunData(stationPlans[station.Id], bar.Id, bar.Name, bar.SlotNumber, bar.ChipCount,
                                manualTest?.Mode == ManualTestMode.SingleChip ? [manualTest.ChipNumber] : null,
                                evaluateAutomaticGrades: manualTest?.Mode != ManualTestMode.SingleChip)
                            {
                                TestRunId = run.Id, StationName = station.Name, Operator = run.Operator,
                                MagazinePosition = bar.MagazinePosition,
                                ChartImageExporter = new OperationChartImageExporter(plotConfiguration[station.Id].Library.Types),
                                ChartImageTargets = chartImageTargets[station.Id],
                                Product = csvFileInfo.Product,
                                Batch = csvFileInfo.Batch,
                                Wafer = csvFileInfo.Wafer,
                                ModelName = csvFileInfo.ModelName,
                                ModelCode = csvFileInfo.ModelCode,
                                SoftwareVersion = csvFileInfo.SoftwareVersion,
                                TestStartTime = run.StartedAt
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
                                host.UiDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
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
                                host.QueueLog(station.Name, entry.Message);
                            });
                            var records = new Callback<OperationChipMeasurement>(_ => { });
                            async Task Commit(OperationChipMeasurement m)
                            {
                                await resultStore.CommitAsync(m.Result).ConfigureAwait(false);
                                await pendingMeasurements.Writer.WriteAsync(m).ConfigureAwait(false);
                            }
                            var scope = session?.CreateScope(station.Id);
                            var runner = await Task.Run(() => execution.CreateRunner(data, common, progress, logger, records,
                                token, scope, Commit, executionFilter: manualTest?.ExecutionFilter));
                            job.Runners[station.Id] = runner;
                            // 采集端只累积点，UI 每 100 ms 取一次有变化的快照，避免每点复制数组或排队刷新。
                            curveTimer = new DispatcherTimer(DispatcherPriority.Background, host.UiDispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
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
                                stage.State = station.State = OperationState.EndedEarly;
                                stage.EndCompleted = true;
                                station.CurrentStep = result.EndReason ?? "提前结束";
                                host.AddLog(station.Name, $"本根 Bar 提前结束：{station.CurrentStep}");
                                return;
                            }
                            if (result.State != FlowExecutionState.Completed)
                                throw result.Error ?? new InvalidOperationException(LangService.Instance.GetValue("UiFlowExecutionFailed"));
                            foreach (var deferred in data.DeferredBarActions)
                                if (deferredActions.All(existing => !string.Equals(existing.ActionId, deferred.ActionId, StringComparison.Ordinal)))
                                    deferredActions.Add(deferred);
                            stage.State = station.State = OperationState.Completed;
                            stage.EndCompleted = true;
                            station.CurrentStep = LangService.Instance.GetValue("UiEndHandlerCompleted");
                        }
                        catch
                        {
                            if (started || key == Guid.Empty && bar.Stages.Any(s => s.State == OperationState.Completed))
                            {
                                stage.State = station.State = token.IsCancellationRequested ? OperationState.Interrupted : OperationState.Failed;
                                station.CurrentStep = token.IsCancellationRequested
                                    ? LangService.Instance.GetValue("UiStopped")
                                    : LangService.Instance.GetValue("UiExecutionFailed");
                            }
                            if (route is null && started && !token.IsCancellationRequested)
                                session?.Invalidate(station.Id, LangService.Instance.GetValue("UiFlowExecutionFailed"));
                            throw;
                        }
                        finally
                        {
                            DrainMeasurements();
                            curveTimer?.Stop();
                            // 动作可能在两个 Tick 之间结束或失败，最后一帧也必须反映对应图表的状态。
                            RefreshPreview();
                            job.Runners.Remove(station.Id);
                            job.ActiveBars.Remove(station.Id);
                        }
                    }

                    await resultStore.FinishAsync(run, endedEarly ? BarTestRunState.Interrupted : BarTestRunState.Completed);
                    if (!endedEarly && deferredActions.Count > 0)
                    {
                        var completionContext = new BarCompletionContext(run).With(csvFileInfo);
                        if (csvTemplate is not null) completionContext.With(csvTemplate);
                        foreach (var actionRequest in deferredActions)
                        {
                            try
                            {
                                var output = await execution.ExecuteDeferredActionAsync(actionRequest, completionContext, token);
                                if (!string.IsNullOrWhiteSpace(output)) host.AddLog("CSV", output);
                            }
                            catch (CsvReportServerCopyException ex)
                            {
                                var msg = LangService.Instance.Format("DataStorageServerCopyFailed0", ex.LocalPath);
                                host.SetMessage(msg);
                                Serilog.Log.Error(ex, "轮次 {TestRunId} 的 CSV 服务器副本保存失败", run.Id);
                                host.AddLog("CSV", msg);
                            }
                            catch (Exception ex)
                            {
                                var msg = LangService.Instance.GetValue("UiMeasurementCsvExportFailed");
                                host.SetMessage(msg);
                                Serilog.Log.Error(ex, "轮次 {TestRunId} 延迟动作 {ActionId} 执行失败", run.Id, actionRequest.ActionId);
                                host.AddLog("CSV", msg);
                            }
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
                        await resultStore.FinishAsync(run, interrupted ? BarTestRunState.Interrupted : BarTestRunState.Failed);
                    }
                    throw;
                }
                finally
                {
                    bar.RefreshTotals();
                    host.NotifyState();
                    host.OnSessionResultsChanged();
                }
            }
        }
        catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "测试执行失败");
            var msg = ex is FlowConfigurationException || materialController is not null
                ? LangService.Instance.TranslateMessage(ex.Message)
                : LangService.Instance.GetValue("UiTestRunFailed");
            host.SetMessage(msg);
            host.AddLog(LangService.Instance.GetValue("UiRun"), msg);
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
            {
                station.State = OperationState.Idle;
                station.CurrentStep = "";
            }
            _jobs.Remove(key);
            job.Cancellation.Dispose();
            host.NotifyState();
            foreach (var station in stations) station.SetChartConfigurationSnapshot(false);
            if (!IsBusy && host.IsConfigurationPending) host.OnPlotTypesChanged();
            host.OnJobFinished(stations, lastCompletedBar, lastCompletedChip);
            completion.TrySetResult(true);
        }
    }

    private static void TryControl(ProcessExecutionControl control, bool pause)
    {
        try
        {
            if (pause && control.State == FlowExecutionState.Running) control.Pause();
            else if (!pause && control.State == FlowExecutionState.Paused) control.Resume();
        }
        catch (InvalidOperationException) when (control.State is FlowExecutionState.Completed or FlowExecutionState.EndedEarly or FlowExecutionState.Cancelled or FlowExecutionState.Failed) { }
    }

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
            var station = job.Stations.Single(s => s.Id == pair.Key);
            station.State = state;
            pair.Value.RefreshTotals();
        }
        host.NotifyState();
    }

    private void Cancel(RunJob job, bool invalidate = true)
    {
        if (job.Cancellation.IsCancellationRequested) return;
        job.Cancellation.Cancel();
        job.ResumeSignal?.TrySetResult(true);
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
        if (invalidate && !job.IsManual && _signalSession is { } session)
            foreach (var station in job.Stations) session.Invalidate(station.Id, $"{station.Name} 已停止。");
        host.NotifyState();
    }

    /// <summary>同一型号、料盒共享许可；新建 Runner 不会重新添加初始许可。</summary>
    private FlowSignalSession EnsureSignalSession(ProcessCondition common, IReadOnlyCollection<Guid> startingStations)
    {
        var definitions = common.EnabledStations.Select(s => new FlowStationConfiguration(s.Id,
            s.Info?.Description ?? s.Id.ToString(), s.FlowConfiguration ?? new FlowConfiguration())).ToArray();
        // 只比较执行内容；平移、缩放和节点尺寸变化不会重置现场握手。
        var signature = JsonConvert.SerializeObject(definitions.Select(s => new
        {
            s.Id,
            Nodes = s.Configuration.Nodes.Select(n => new { n.Id, n.Kind, n.ActionId, n.Mode, n.Script, n.Parameters }),
            s.Configuration.Connections
        }));
        if (_signalSession is not null && (_coordinationModelId != context.ActiveModel?.Id || _coordinationSignature != signature))
        {
            if (IsBusy) throw new InvalidOperationException("流程配置已变化，请等待正在运行的工位停止后重新开始。");
            // 新配置只在整线空闲时应用，不能释放其它工位正在使用的会话。
            DisposeSignalSession();
        }
        if (_signalSession is { } current)
        {
            foreach (var id in startingStations.Where(IsCoordinationBlocked))
            {
                var related = current.RelatedStations(id);
                if (_jobs.Values.Any(j => j.Stations.Any(s => related.Contains(s.Id))))
                    throw new InvalidOperationException("协作工位正在停止，请等待停止完成后重新开始。");
                // 有效组保留现场许可；只有本次启动所涉及的失效组恢复初始许可。
                current.Reset(id);
                host.AddLog("协作", "相关工位已停止，开始前已恢复协作初始许可。");
            }
            return current;
        }
        ValidateStationSignalParticipation(definitions, common.StationConditions.Where(station => station.Info?.IsEnabled == false));
        var session = new FlowSignalSession(definitions);
        _signalSession = session;
        _coordinationModelId = context.ActiveModel?.Id;
        _coordinationSignature = signature;
        _coordinationStations.UnionWith(definitions.Select(d => d.Id));
        _signalInvalidated = (ids, reason) => SignalGroupInvalidated(session, ids, reason);
        session.Invalidated += _signalInvalidated;
        return session;
    }

    private static void ValidateStationSignalParticipation(IReadOnlyList<FlowStationConfiguration> enabled,
        IEnumerable<StationCondition> disabledStations)
    {
        var disabled = disabledStations.ToDictionary(station => station.Id);
        if (disabled.Count == 0) return;

        var issues = new List<FlowIssue>();
        var availableTargets = new HashSet<FlowSignalAddress>();
        var lang = LangService.Instance;
        foreach (var station in enabled)
        foreach (var node in station.Configuration.Nodes.Where(n => n.IsEnabled() && n.GetActionId() == PublishSignalAction.Id))
        {
            if (!FlowSignalAddress.TryParse(node.Parameters.GetValueOrDefault(nameof(PublishSignalAction.Target)), out var target)) continue;
            if (disabled.TryGetValue(target.StationId, out var destination))
                issues.Add(new(lang.Format("UiSignalTargetsDisabledStation", station.Name, node.Name, destination.Info?.Description), node.Id));
            else availableTargets.Add(target);
        }

        // 只有发送方全部停用且没有超时或初始许可的等待，才因启用状态在启动前拒绝。
        var disabledSenders = disabled.Values.SelectMany(station => (station.FlowConfiguration?.Nodes ?? [])
            .Where(node => node.IsEnabled() && node.GetActionId() == PublishSignalAction.Id)
            .Select(node => (Station: station, Target: node.Parameters.GetValueOrDefault(nameof(PublishSignalAction.Target)))))
            .Where(sender => FlowSignalAddress.TryParse(sender.Target, out _))
            .ToLookup(sender => FlowSignalAddress.Parse(sender.Target!), sender => sender.Station.Info?.Description);
        foreach (var station in enabled)
        foreach (var node in station.Configuration.Nodes.Where(n => n.IsEnabled() && n.GetActionId() == WaitSignalAction.Id))
        {
            var name = node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.SignalName))?.Trim();
            var signal = new FlowSignalAddress(station.Id, name ?? "");
            var hasTimeout = int.TryParse(node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.TimeoutMilliseconds)), out var timeout) && timeout > 0;
            var hasInitialPermit = bool.TryParse(node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.InitialPermit)), out var permit) && permit;
            if (!hasTimeout && !hasInitialPermit && !availableTargets.Contains(signal) && disabledSenders.Contains(signal))
                issues.Add(new(lang.Format("UiSignalNeedsDisabledStation", station.Name, node.Name,
                    string.Join("、", disabledSenders[signal].Distinct())), node.Id));
        }
        if (issues.Count > 0) throw new FlowConfigurationException(issues);
    }

    private bool IsCoordinationBlocked(Guid stationId) => _signalSession is not null
        && _coordinationStations.Contains(stationId) && _signalSession.IsInvalid(stationId);

    /// <summary>先保留故障工位的失败状态，再取消有信号依赖的任务，独立组继续运行。</summary>
    private void SignalGroupInvalidated(FlowSignalSession source, IReadOnlyCollection<Guid> stationIds, string reason)
    {
        void Apply()
        {
            // 排队的旧通知不能取消恢复后新建的任务，也不能影响新配置的会话。
            if (!ReferenceEquals(_signalSession, source)) return;
            var invalid = stationIds.Where(source.IsInvalid).ToHashSet();
            if (invalid.Count == 0) return;
            foreach (var job in _jobs.Values.Where(j => j.Stations.Any(s => invalid.Contains(s.Id))).ToArray())
                Cancel(job, invalidate: false);
            var msg = $"协作已中断，相关工位停止后可重新开始：{reason}";
            host.SetMessage(msg);
            host.AddLog("协作", msg);
            host.NotifyState();
        }
        if (host.UiDispatcher.CheckAccess()) Apply();
        else host.UiDispatcher.BeginInvoke(new Action(Apply));
    }

    public void DisposeSignalSession()
    {
        if (_signalSession is { } session)
        {
            session.Invalidated -= _signalInvalidated;
            session.Dispose();
        }
        _signalSession = null;
        _coordinationSignature = null;
        _coordinationModelId = null;
        _signalInvalidated = null;
        _coordinationStations.Clear();
    }
}
