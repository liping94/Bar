using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using BarChip.Flow;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using FlowEngine;
using BarChip.PermissionControl;
using Prism.Mvvm;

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
    private string _runSummary = "尚未试运行。", _runStationName = "";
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
    public ObservableCollection<FlowRunLogItem> RunLogs { get; } = new();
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
        RunSummary = "正在停止，等待当前操作响应取消并释放设备…";
        try { _runCancellation.Cancel(); }
        catch (AggregateException ex) { AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Error, "取消回调异常", ex)); }
    }

    /// <summary>
    /// 校验当前工位的编辑快照并启动真实设备试运行。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task RunAsync()
    {
        if (!PermissionSession.Current.CanAccess("Test.Parameters.Flow")) { Status = "当前账号无权试运行流程。"; return; }
        if (Station is not { } station || IsRunning) return;
        var epoch = _stationEpoch;
        _runStationEpoch = epoch;
        var revision = _revision;
        using var cancellation = new CancellationTokenSource();
        _runCancellation = cancellation;
        IsStopping = false; IsRunning = true; IsRunPanelOpen = true;
        RunSteps.Clear(); RunLogs.Clear(); Issues.Clear();
        foreach (var node in Nodes) node.RunState = FlowNodeRunState.None;
        RunStationName = station.Info?.Description is { Length: > 0 } name ? name : $"工位 {station.Id}";
        RunSummary = "正在校验流程和脚本…";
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
            var snapshot = FlowEditorServices.CaptureSnapshot(station);
            var common = _context.Condition is { } condition ? FlowEditorServices.CaptureSnapshot(condition) : null;
            AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Information,
                $"试运行“{RunStationName}”：使用工位绑定的真实设备和当前编辑快照。"));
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
            RunSummary = "试运行中";
            var process = new ProcessDefinition($"{RunStationName} · 试运行").Add(definition);
            if (common is not null) process.WithCommonSettings(common);
            var result = await Task.Run(() => new ProcessRunner<object>(process, mailbox)
                .RunAsync(Services.CreateRunData(), cancellation.Token), cancellation.Token);
            Drain();
            RunSummary = result.State switch
            {
                FlowExecutionState.Completed => $"试运行完成 · {watch.Elapsed.TotalSeconds:F2} 秒",
                FlowExecutionState.Cancelled => $"试运行已停止 · {watch.Elapsed.TotalSeconds:F2} 秒",
                _ => $"试运行失败：{result.Error?.GetBaseException().Message}"
            };
        }
        catch (FlowConfigurationException ex)
        {
            if (SameStation() && revision == _revision)
                foreach (var issue in ex.Issues) Issues.Add(issue);
            RunSummary = $"无法试运行：发现 {ex.Issues.Count} 个配置问题。";
            foreach (var issue in ex.Issues) AddRunLog(new(DateTimeOffset.Now, FlowLogLevel.Error, issue.Message));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { RunSummary = "试运行已停止。"; }
        catch (Exception ex)
        {
            RunSummary = $"试运行失败：{ex.GetBaseException().Message}";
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

/// <summary>
/// 流程试运行的日志记录。
/// </summary>
/// <param name="Timestamp">事件发生时间。</param>
/// <param name="Level">日志级别。</param>
/// <param name="Message">提示或日志消息。</param>
/// <param name="Detail">详细信息。</param>
public sealed record FlowRunLogItem(DateTimeOffset Timestamp, string Level, string Message, string? Detail)
{
    /// <summary>
    /// 文本内容。
    /// </summary>
    public string Text => $"{Timestamp:HH:mm:ss.fff} [{Level}] {Message}" + (Detail is null ? "" : $"\n{Detail}");
}

/// <summary>
/// 初始化 FlowRunStepViewModel 实例。
/// </summary>
/// <param name="nodeId">流程节点标识。</param>
/// <param name="name">名称。</param>
public sealed class FlowRunStepViewModel(Guid nodeId, string name) : BindableBase
{
    private FlowNodeRunState _state = FlowNodeRunState.Pending;
    private TimeSpan _elapsed;
    private string? _error;
    /// <summary>
    /// 流程节点标识。
    /// </summary>
    public Guid NodeId { get; } = nodeId;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; } = name;
    /// <summary>
    /// 运行状态。
    /// </summary>
    public FlowNodeRunState State => _state;
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string? Error => _error;
    /// <summary>
    /// 状态说明文本。
    /// </summary>
    public string StatusText => $"{StateText(State)}" + (_elapsed > TimeSpan.Zero ? $" · {_elapsed.TotalSeconds:F2}s" : "");
    /// <summary>
    /// 更新当前对象的显示或运行状态。
    /// </summary>
    /// <param name="progress">执行进度。</param>
    internal void Update(FlowNodeRunProgress progress)
    {
        _state = progress.State; _elapsed = progress.Elapsed; _error = progress.Error;
        RaisePropertyChanged(nameof(State)); RaisePropertyChanged(nameof(StatusText)); RaisePropertyChanged(nameof(Error));
    }
    /// <summary>
    /// 将流程状态转换为界面文字。
    /// </summary>
    /// <param name="state">运行状态。</param>
    /// <returns>流程状态对应的显示文字。</returns>
    public static string StateText(FlowNodeRunState state) => state switch
    {
        FlowNodeRunState.Pending => "等待执行", FlowNodeRunState.Running => "执行中",
        FlowNodeRunState.Completed => "已完成", FlowNodeRunState.Failed => "失败",
        FlowNodeRunState.Cancelled => "已停止", FlowNodeRunState.NotExecuted => "未执行", _ => ""
    };
}
