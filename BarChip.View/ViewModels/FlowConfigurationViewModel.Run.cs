using BarChip.Common.Serialization;
using BarChip.Common.Models;
using BarChip.Flow.Configuration;
using BarChip.Flow.Operation;
using BarChip.Flow.Preflight;
using BarChip.Flow.Runtime;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.ViewModels.Flow;
using BarChip.View.Services.Operation;
using BarChip.View.Services.Plots;
using CommunityToolkit.Mvvm.Input;
using FlowEngine;

namespace BarChip.View.ViewModels;

public partial class FlowConfigurationViewModel
{
    private CancellationTokenSource? _runCancellation;
    private FlowSignalSession? _trialSession;
    private string? _selectedTestSignal;
    public ObservableCollection<KeyValuePair<string, string>> TestSignals { get; } = new();
    public string? SelectedTestSignal
    {
        get => _selectedTestSignal;
        set { SetProperty(ref _selectedTestSignal, value); PublishTestSignalCommand.NotifyCanExecuteChanged(); }
    }
    public IRelayCommand PublishTestSignalCommand { get; private set; } = null!;
    private long _configurationVersion;
    private long _runConfigurationVersion;
    /// <summary>
    /// 是否允许定位运行步骤。
    /// </summary>
    public bool CanLocateRunSteps => ConfigurationVersion == _runConfigurationVersion;
    private bool _isRunning, _isStopping, _isRunPanelOpen;
    private string _runSummary = Language.LangService.Instance.GetValue("UiNoTrialRunYet"), _runStationName = "";
    /// <summary>
    /// 流程运行命令。
    /// </summary>
    public IAsyncRelayCommand RunCommand { get; private set; } = null!;
    /// <summary>
    /// 停止流程运行命令。
    /// </summary>
    public IRelayCommand StopRunCommand { get; private set; } = null!;
    /// <summary>
    /// 关闭运行面板命令。
    /// </summary>
    public IRelayCommand CloseRunPanelCommand { get; private set; } = null!;
    /// <summary>
    /// 本次执行的步骤集合。
    /// </summary>
    public ObservableCollection<FlowRunStepViewModel> RunSteps { get; } = new();
    /// <summary>
    /// 本次执行的日志集合。
    /// </summary>
    public ObservableCollection<FlowRunLogItemViewModel> RunLogs { get; } = new();
    /// <summary>
    /// 是否正在运行。
    /// </summary>
    public bool IsRunning
    {
        get => _isRunning;
        private set { SetProperty(ref _isRunning, value); RunCommand.NotifyCanExecuteChanged(); StopRunCommand.NotifyCanExecuteChanged(); PublishTestSignalCommand.NotifyCanExecuteChanged(); }
    }
    /// <summary>
    /// 是否正在等待运行停止。
    /// </summary>
    public bool IsStopping
    {
        get => _isStopping;
        private set { SetProperty(ref _isStopping, value); StopRunCommand.NotifyCanExecuteChanged(); PublishTestSignalCommand.NotifyCanExecuteChanged(); }
    }
    /// <summary>
    /// 运行面板是否打开。
    /// </summary>
    public bool IsRunPanelOpen { get => _isRunPanelOpen; set => SetProperty(ref _isRunPanelOpen, value); }
    /// <summary>
    /// 运行状态摘要。
    /// </summary>
    public string RunSummary { get => _runSummary; private set => SetProperty(ref _runSummary, value); }
    /// <summary>
    /// 运行快照中的工位名称。
    /// </summary>
    public string RunStationName { get => _runStationName; private set => SetProperty(ref _runStationName, value); }
    /// <summary>
    /// 初始化流程试运行、停止和面板控制命令。
    /// </summary>
    private void InitializeRunCommands()
    {
        RunCommand = new AsyncRelayCommand(RunAsync, CanRunTrial);
        StopRunCommand = new RelayCommand(StopRun, () => IsRunning && !IsStopping);
        CloseRunPanelCommand = new RelayCommand(() => IsRunPanelOpen = false);
        PublishTestSignalCommand = new RelayCommand(PublishTestSignal, () => _trialSession is not null
            && IsRunning && !IsStopping && SelectedTestSignal is not null
            && PermissionSession.Current.CanAccess(PermissionCode));
        System.Windows.WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), RunAccessChanged);
    }
    /// <summary>
    /// 运行操作权限变更。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void RunAccessChanged(object? sender, EventArgs e)
    { RunCommand.NotifyCanExecuteChanged(); PublishTestSignalCommand.NotifyCanExecuteChanged(); }

    private bool CanRunTrial() => HasConfiguration && !IsRunning && !_context.IsSavingRunStructure
        && PermissionSession.Current.CanAccess(PermissionCode)
        && (IsPreflight ? _context.EnabledStations.Any() : Station is { } station && _context.IsStationEnabled(station));

    /// <summary>只操作本次试运行的隔离会话，不会给生产工位添加许可。</summary>
    private void PublishTestSignal()
    {
        if (_trialSession is not { } session || SelectedTestSignal is not { } value) return;
        try
        {
            var address = FlowSignalAddress.Parse(value);
            session.Publish(session.CreateScope(address.StationId), address);
            AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Information, $"手动发送试运行信号：{session.DisplayName(address)}"));
        }
        catch (Exception ex) { AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Error, ex.GetBaseException().Message, ex)); }
    }

    /// <summary>
    /// 只请求协作取消；实际执行退出之前不释放令牌或允许再次运行。
    /// </summary>
    public void StopRun()
    {
        if (_runCancellation is null || IsStopping) return;
        IsStopping = true;
        RunSummary = Language.LangService.Instance.GetValue("UiStoppingWaitingForTheCurrentOperationToCancelAnd");
        try { _runCancellation.Cancel(); }
        catch (AggregateException ex) { AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Error, Language.LangService.Instance.GetValue("UiCancellationCallbackError"), ex)); }
    }

    /// <summary>
    /// 校验当前工位的编辑快照并启动真实设备试运行。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task RunAsync()
    {
        if (!PermissionSession.Current.CanAccess(PermissionCode)) { Status = Language.LangService.Instance.GetValue("UiYourAccountCannotRunAFlowTrial"); return; }
        if (!CanRunTrial()) return;
        if (RunCoordinator.Shared.IsStopping) return;
        var isPreflight = IsPreflight;
        var station = Station;
        var version = ConfigurationVersion;
        _runConfigurationVersion = version;
        RaisePropertyChanged(nameof(CanLocateRunSteps));
        var revision = _revision;
        using var cancellation = new CancellationTokenSource();
        using var registration = RunCoordinator.Shared.Register(cancellation.Cancel);
        _runCancellation = cancellation;
        IsStopping = false; IsRunning = true; IsRunPanelOpen = true;
        RunSteps.Clear(); RunLogs.Clear(); Issues.Clear();
        foreach (var node in Nodes) node.RunState = FlowNodeRunState.None;
        RunStationName = isPreflight ? Language.LangService.Instance.GetValue("TsvMenuPreflight")
            : ((IOperationStationSettings)station!).StationName;
        RunSummary = Language.LangService.Instance.GetValue("UiValidatingFlowAndScripts");
        var watch = Stopwatch.StartNew();
        var trialId = Guid.NewGuid();
        using var trialLog = Serilog.Context.LogContext.PushProperty("TrialRunId", trialId);
        using var stationLog = Serilog.Context.LogContext.PushProperty("StationId", station?.Id);
        var mailbox = new RunMailbox(station?.Id, trialId);
        bool SameConfiguration() => version == ConfigurationVersion;
        void Drain()
        {
            while (mailbox.States.TryDequeue(out var update))
            {
                var step = RunSteps.FirstOrDefault(s => s.NodeId == update.NodeId);
                step?.Update(update);
                if (SameConfiguration() && Nodes.FirstOrDefault(n => n.Model.Id == update.NodeId) is { } node)
                    node.RunState = update.State;
            }
            while (mailbox.Logs.TryDequeue(out var log)) AddRunLog(log);
        }
        // 高频日志合并回 UI，保留最近 500 条，避免脚本日志淹没 Dispatcher。
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => Drain();
        timer.Start();
        try
        {
            // 在 UI 线程捕获未保存配置。整个执行链只持有这份独立快照。
            var common = _context.Condition is not null ? _context.CaptureRuntimeCondition() : null;
            var snapshot = isPreflight ? null
                : common?.StationConditions.FirstOrDefault(candidate => candidate.Id == station!.Id)
                  ?? ConfigurationSnapshot.Capture(station!);
            if (common is not null)
            {
                common.MachineTestSettings = await _context.MachineTestSettingsStore.ReadAsync(cancellation.Token);
                common.DataStorageSettings = await _context.DataStorage.ReadAsync(cancellation.Token);
            }
            FlowConfiguration graph;
            Func<Task<(FlowExecutionState State, string? EndReason, Exception? Error)>> execute;
            if (isPreflight)
            {
                graph = common!.PreflightFlow;
                var data = new ProductionPreflightData(common.EnabledStations.ToArray());
                var runner = await Task.Run(() => ProductionPreflight.CreateRunner(Services, graph,
                    RunStationName, common, mailbox, mailbox, cancellation.Token), cancellation.Token);
                execute = async () =>
                {
                    var result = await runner.RunAsync(data, cancellation.Token).ConfigureAwait(false);
                    return (result.State, result.EndReason, result.Error);
                };
            }
            else
            {
                graph = snapshot!.FlowConfiguration ??= FlowConfiguration.CreateEmpty();
                execute = await PrepareStationTrialAsync(snapshot, common, mailbox, trialId, cancellation.Token);
            }
            cancellation.Token.ThrowIfCancellationRequested();
            // 分支未选中的节点也列出，并在结束后标记未执行，不能再按单链预先推测路线。
            foreach (var current in RunStepOrder(graph))
            {
                if (current.HasExecution())
                {
                    RunSteps.Add(new(current.Id, current.Name));
                    if (SameConfiguration() && Nodes.FirstOrDefault(n => n.Model.Id == current.Id) is { } node)
                        node.RunState = FlowNodeRunState.Pending;
                }
            }
            RunSummary = Language.LangService.Instance.GetValue("UiTrialRunning");
            var result = await Task.Run(execute, cancellation.Token);
            Drain();
            var language = Language.LangService.Instance;
            RunSummary = isPreflight && result.State is FlowExecutionState.EndedEarly or FlowExecutionState.Failed
                ? language.Format("UiPreflightBlocked0", language.TranslateMessage(result.EndReason
                    ?? result.Error?.GetBaseException().Message ?? language.GetValue("UiTrialRunFailed")))
                : result.State switch
            {
                FlowExecutionState.Completed => Language.LangService.Instance.Format("UiTrialCompleted0F2S", watch.Elapsed.TotalSeconds),
                FlowExecutionState.EndedEarly => $"试运行提前结束：{result.EndReason}",
                FlowExecutionState.Cancelled => Language.LangService.Instance.Format("UiTrialStopped0F2S", watch.Elapsed.TotalSeconds),
                _ => Language.LangService.Instance.GetValue("UiTrialRunFailed")
            };
        }
        catch (FlowConfigurationException ex)
        {
            if (ex.InnerException is { } cause) Serilog.Log.Error(cause, "准备试运行失败");
            if (SameConfiguration() && revision == _revision)
                foreach (var issue in ex.Issues) Issues.Add(issue);
            RunSummary = Language.LangService.Instance.Format("UiCannotRunTrial0ConfigurationIssuesFound", ex.Issues.Count);
            foreach (var issue in ex.Issues) AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Error, issue.Message));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { RunSummary = Language.LangService.Instance.GetValue("UiTrialRunStopped"); }
        catch (Exception ex)
        {
            RunSummary = Language.LangService.Instance.GetValue("UiTrialRunFailed");
            Serilog.Log.Error(ex, "{Message}", RunSummary);
        }
        finally
        {
            timer.Stop(); Drain();
            foreach (var step in RunSteps.Where(s => s.State == FlowNodeRunState.Pending))
            {
                step.Update(new(step.NodeId, step.Name, FlowNodeRunState.NotExecuted, TimeSpan.Zero));
                if (SameConfiguration() && Nodes.FirstOrDefault(n => n.Model.Id == step.NodeId) is { } node)
                    node.RunState = FlowNodeRunState.NotExecuted;
            }
            AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Information, RunSummary));
            _trialSession?.Dispose(); _trialSession = null;
            _runCancellation = null; IsRunning = false; IsStopping = false;
        }
    }

    private async Task<Func<Task<(FlowExecutionState State, string? EndReason, Exception? Error)>>> PrepareStationTrialAsync(
        StationCondition snapshot, ProcessCondition? common, RunMailbox mailbox, Guid trialId, CancellationToken cancellationToken)
    {
        var plotTypes = _context.GetPlotTypes(snapshot.Id).GetAll();
        var trialStations = common?.EnabledStations ?? new[] { snapshot };
        _trialSession = new FlowSignalSession(trialStations.Select(s => new FlowStationConfiguration(s.Id,
            s.Info?.Description ?? s.Id.ToString(), s.FlowConfiguration ?? FlowConfiguration.CreateEmpty())));
        TestSignals.Clear();
        foreach (var signal in _trialSession.Signals)
            TestSignals.Add(new(signal.Address.ToString(), _trialSession.DisplayName(signal.Address)));
        SelectedTestSignal = TestSignals.FirstOrDefault().Key;
        PublishTestSignalCommand.NotifyCanExecuteChanged();
        var scope = _trialSession.CreateScope(snapshot.Id);
        AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Information,
            Language.LangService.Instance.Format("UiTrialRun0UsingRealStationDevicesAndThe", RunStationName)));
        // 默认业务数据使用同一份工位快照，宿主自定义数据仍可走通用引擎。
        var execution = new OperationExecutionService(Services);
        var runData = await Task.Run(() => Services.CreateRunData(() => new OperationRunData(
            execution.PrepareStation(snapshot, cancellationToken, trial: true), trialId, "trial", 1, 1)
            {
                StationName = RunStationName,
                Wafer = common?.OperationCondition.Wafer,
                ModelName = _context.ActiveModel?.Name,
                ModelCode = _context.ActiveModel?.Code,
                SoftwareVersion = Common.AppInfo.Instance.Version?.ToString(),
                TestStartTime = DateTimeOffset.Now
            }), cancellationToken);
        if (runData is OperationRunData operationData)
        {
            var runner = await Task.Run(() => execution.CreateRunner(operationData, common, mailbox, mailbox,
                null, cancellationToken, scope, trial: true), cancellationToken);
            operationData.ChartImageExporter ??= new OperationChartImageExporter(plotTypes);
            if (operationData.ChartImageTargets.Count == 0)
                operationData.ChartImageTargets = OperationChartInstances.CreateTargets(snapshot, plotTypes, Services.Catalog, operationData.PointPlan);
            return async () =>
            {
                var result = await runner.RunAsync(operationData, cancellationToken).ConfigureAwait(false);
                return (result.State, result.EndReason, result.Error);
            };
        }

        var definition = await Task.Run(() => Services.Builder.BuildStation(
            snapshot.FlowConfiguration!, RunStationName, Services.CreateAction,
            snapshot, mailbox, cancellationToken, scope), cancellationToken);
        var process = new ProcessDefinition(Language.LangService.Instance.Format("Ui0TrialRun", RunStationName)).Add(definition);
        if (common is not null) process.WithCommonSettings(common);
        var genericRunner = new ProcessRunner<object>(process, mailbox);
        return async () =>
        {
            var result = await genericRunner.RunAsync(runData, cancellationToken).ConfigureAwait(false);
            return (result.State, result.EndReason, result.Error);
        };
    }
    /// <summary>
    /// 添加当前运行的日志。
    /// </summary>
    /// <param name="entry">当前条目。</param>
    private void AddRunLog(FlowLogEntry entry)
    {
        while (RunLogs.Count >= 500) RunLogs.RemoveAt(0);
        RunLogs.Add(new(entry.Timestamp, entry.Level.ToString(), entry.Message));
    }

    /// <summary>以拓扑顺序展示全部分支；同级节点保留配置顺序，结束节点自然排在最后。</summary>
    private static IEnumerable<FlowNode> RunStepOrder(FlowConfiguration graph)
    {
        var indegree = graph.Nodes.ToDictionary(n => n.Id, n => graph.Connections.Count(e => e.TargetId == n.Id));
        var indexed = graph.Nodes.Select((node, index) => (node, index)).ToDictionary(p => p.node.Id);
        var pending = new PriorityQueue<FlowNode, int>();
        foreach (var (node, index) in indexed.Values.Where(p => indegree[p.node.Id] == 0)) pending.Enqueue(node, index);
        while (pending.TryDequeue(out var node, out _))
        {
            yield return node;
            foreach (var edge in graph.Connections.Where(e => e.SourceId == node.Id))
                if (--indegree[edge.TargetId] == 0) pending.Enqueue(indexed[edge.TargetId].node, indexed[edge.TargetId].index);
        }
    }

    private sealed class RunMailbox(Guid? stationId, Guid trialId) : IFlowLogger, IProgress<FlowNodeRunProgress>
    {
        /// <summary>
        /// 运行日志集合。
        /// </summary>
        public ConcurrentQueue<FlowLogEntry> Logs { get; } = new();
        /// <summary>
        /// 条目状态集合。
        /// </summary>
        public ConcurrentQueue<FlowNodeRunProgress> States { get; } = new();
        /// <summary>
        /// 报告执行进度并更新运行状态。
        /// </summary>
        /// <param name="value">待处理的值。</param>
        public void Report(FlowNodeRunProgress value) => States.Enqueue(value);
        /// <summary>
        /// 记录一条运行日志。
        /// </summary>
        /// <param name="entry">当前条目。</param>
        public void Log(FlowLogEntry entry)
        {
            Serilog.Log.Write(entry.Level == FlowLogLevel.Error ? Serilog.Events.LogEventLevel.Error :
                entry.Level == FlowLogLevel.Warning ? Serilog.Events.LogEventLevel.Warning : Serilog.Events.LogEventLevel.Information,
                entry.Exception, "试运行 {TrialId} 工位 {StationId}: {Message}", trialId, stationId, entry.Message);
            Logs.Enqueue(entry);
            while (Logs.Count > 500) Logs.TryDequeue(out _);
        }
    }
}
