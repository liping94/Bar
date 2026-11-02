using BarChip.Common.Serialization;
using BarChip.Flow.Configuration;
using BarChip.Flow.Runtime;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using BarChip.PermissionControl;
using BarChip.View.ViewModels.Flow;
using CommunityToolkit.Mvvm.Input;
using FlowEngine;

namespace BarChip.View.ViewModels;

public sealed partial class FlowConfigurationViewModel
{
    private CancellationTokenSource? _runCancellation;
    private long _stationEpoch;
    private long _runStationEpoch;
    /// <summary>
    /// 是否允许定位运行步骤。
    /// </summary>
    public bool CanLocateRunSteps => _stationEpoch == _runStationEpoch;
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
        private set { SetProperty(ref _isRunning, value); RunCommand.NotifyCanExecuteChanged(); StopRunCommand.NotifyCanExecuteChanged(); }
    }
    /// <summary>
    /// 是否正在等待运行停止。
    /// </summary>
    public bool IsStopping
    {
        get => _isStopping;
        private set { SetProperty(ref _isStopping, value); StopRunCommand.NotifyCanExecuteChanged(); }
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
        RunCommand = new AsyncRelayCommand(RunAsync, () => HasStation && !IsRunning && PermissionSession.Current.CanAccess("Test.Parameters.Flow"));
        StopRunCommand = new RelayCommand(StopRun, () => IsRunning && !IsStopping);
        CloseRunPanelCommand = new RelayCommand(() => IsRunPanelOpen = false);
        System.Windows.WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), RunAccessChanged);
    }
    /// <summary>
    /// 运行操作权限变更。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void RunAccessChanged(object? sender, EventArgs e) => RunCommand.NotifyCanExecuteChanged();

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
        if (!PermissionSession.Current.CanAccess("Test.Parameters.Flow")) { Status = Language.LangService.Instance.GetValue("UiYourAccountCannotRunAFlowTrial"); return; }
        if (Station is not { } station || IsRunning) return;
        var epoch = _stationEpoch;
        _runStationEpoch = epoch;
        var revision = _revision;
        using var cancellation = new CancellationTokenSource();
        _runCancellation = cancellation;
        IsStopping = false; IsRunning = true; IsRunPanelOpen = true;
        RunSteps.Clear(); RunLogs.Clear(); Issues.Clear();
        foreach (var node in Nodes) node.RunState = FlowNodeRunState.None;
        RunStationName = station.Info?.Description is { Length: > 0 } name ? name : Language.LangService.Instance.Format("UiStation0", station.Id);
        RunSummary = Language.LangService.Instance.GetValue("UiValidatingFlowAndScripts");
        var watch = Stopwatch.StartNew();
        var mailbox = new RunMailbox();
        bool SameStation() => epoch == _stationEpoch && Station?.Id == station.Id;
        void Drain()
        {
            while (mailbox.States.TryDequeue(out var update))
            {
                var step = RunSteps.FirstOrDefault(s => s.NodeId == update.NodeId);
                step?.Update(update);
                if (SameStation() && Nodes.FirstOrDefault(n => n.Model.Id == update.NodeId) is { } node)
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
            var snapshot = ConfigurationSnapshot.Capture(station);
            var common = _context.Condition is { } condition ? ConfigurationSnapshot.Capture(condition) : null;
            AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Information,
                Language.LangService.Instance.Format("UiTrialRun0UsingRealStationDevicesAndThe", RunStationName)));
            var definition = await Task.Run(() => Services.Builder.BuildStation(
                snapshot.FlowConfiguration ?? FlowConfiguration.CreateEmpty(), RunStationName,
                Services.CreateAction, snapshot, mailbox, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            var graph = snapshot.FlowConfiguration!;
            var map = graph.Nodes.ToDictionary(n => n.Id);
            var next = graph.Connections.ToDictionary(e => e.SourceId, e => e.TargetId);
            var current = graph.Nodes.Single(n => n.Kind == FlowNodeKind.Start);
            while (true)
            {
                if (current.HasExecution())
                {
                    RunSteps.Add(new(current.Id, current.Name));
                    if (SameStation() && Nodes.FirstOrDefault(n => n.Model.Id == current.Id) is { } node)
                        node.RunState = FlowNodeRunState.Pending;
                }
                if (!next.TryGetValue(current.Id, out var id)) break;
                current = map[id];
            }
            RunSummary = Language.LangService.Instance.GetValue("UiTrialRunning");
            var process = new ProcessDefinition(Language.LangService.Instance.Format("Ui0TrialRun", RunStationName)).Add(definition);
            if (common is not null) process.WithCommonSettings(common);
            var result = await Task.Run(() => new ProcessRunner<object>(process, mailbox)
                .RunAsync(Services.CreateRunData(), cancellation.Token), cancellation.Token);
            Drain();
            RunSummary = result.State switch
            {
                FlowExecutionState.Completed => Language.LangService.Instance.Format("UiTrialCompleted0F2S", watch.Elapsed.TotalSeconds),
                FlowExecutionState.Cancelled => Language.LangService.Instance.Format("UiTrialStopped0F2S", watch.Elapsed.TotalSeconds),
                _ => Language.LangService.Instance.Format("UiTrialRunFailed0", result.Error?.GetBaseException().Message)
            };
        }
        catch (FlowConfigurationException ex)
        {
            if (SameStation() && revision == _revision)
                foreach (var issue in ex.Issues) Issues.Add(issue);
            RunSummary = Language.LangService.Instance.Format("UiCannotRunTrial0ConfigurationIssuesFound", ex.Issues.Count);
            foreach (var issue in ex.Issues) AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Error, issue.Message));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { RunSummary = Language.LangService.Instance.GetValue("UiTrialRunStopped"); }
        catch (Exception ex)
        {
            RunSummary = Language.LangService.Instance.Format("UiTrialRunFailed0", ex.GetBaseException().Message);
            AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Error, RunSummary, ex));
        }
        finally
        {
            timer.Stop(); Drain();
            foreach (var step in RunSteps.Where(s => s.State == FlowNodeRunState.Pending))
            {
                step.Update(new(step.NodeId, step.Name, FlowNodeRunState.NotExecuted, TimeSpan.Zero));
                if (SameStation() && Nodes.FirstOrDefault(n => n.Model.Id == step.NodeId) is { } node)
                    node.RunState = FlowNodeRunState.NotExecuted;
            }
            AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Information, RunSummary));
            _runCancellation = null; IsRunning = false; IsStopping = false;
        }
    }
    /// <summary>
    /// 添加当前运行的日志。
    /// </summary>
    /// <param name="entry">当前条目。</param>
    private void AddRunLog(FlowLogEntry entry)
    {
        while (RunLogs.Count >= 500) RunLogs.RemoveAt(0);
        RunLogs.Add(new(entry.Timestamp, entry.Level.ToString(), entry.Message,
            entry.Exception?.ToString()));
    }
    private sealed class RunMailbox : IFlowLogger, IProgress<FlowNodeRunProgress>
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
            Logs.Enqueue(entry);
            while (Logs.Count > 500) Logs.TryDequeue(out _);
        }
    }
}
