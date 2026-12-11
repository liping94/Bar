using System.Diagnostics;
using BarChip.Flow.Configuration;
using BarChip.Flow.Preflight;
using FlowEngine;

namespace BarChip.Flow.Runtime;

/// <summary>一次图遍历的状态；只有当前选择的路线会运行，异常保留给恢复节点读取。</summary>
public sealed class FlowGraphState
{
    public Exception? LastError { get; set; }
    public bool OnAlternativePath { get; set; }
}

/// <summary>每个节点独立的出口选择和调用身份，流程控制仍委托给同一 Runner。</summary>
public sealed class FlowNodeExecutionContext(IProcessContext source, IFlowAction action,
    FlowRunScope? scope, FlowGraphState state, Action<string>? waiting = null, Guid nodeId = default) : IProcessContext
{
    public Guid NodeId { get; } = nodeId;
    public FlowRunScope? Scope { get; } = scope;
    internal Exception? ReportedFailure { get; set; }
    public ProcessDefinition Process => source.Process;
    public StationDefinition Station => source.Station;
    public IFlowAction Action => action;
    public bool IsEndRequested => source.IsEndRequested;
    public FlowOutput SelectedOutput { get; private set; }
    public Exception? LastError => state.LastError;
    public void ReportWaiting(string signal) => waiting?.Invoke(signal);
    public void EndFlow(string reason) => source.EndFlow(reason);
    public void SelectOutput(FlowOutput output)
    {
        if (output is not (FlowOutput.Success or FlowOutput.ConditionNotMet))
            throw new ArgumentOutOfRangeException(nameof(output), "异常出口由执行器捕获异常后选择。");
        SelectedOutput = output;
    }
    public T GetData<T>() where T : class => source.GetData<T>();
    public T GetCommonSettings<T>() where T : class => source.GetCommonSettings<T>();
    public T GetStationSettings<T>() where T : class => source.GetStationSettings<T>();
    public Task WaitIfPausedAsync(CancellationToken token) => source.WaitIfPausedAsync(token);
    public void Log(string message, FlowLogLevel level = FlowLogLevel.Information, Exception? exception = null)
        => source.Log(message, level, exception);
}

public sealed class FlowExecutionPlan
{
    public IReadOnlyDictionary<Guid, FlowNode> Nodes { get; }
    public IReadOnlyDictionary<Guid, IFlowAction> Actions { get; }
    public IReadOnlyDictionary<Guid, FlowActionAttribute> Metadata { get; }
    public Guid StartId { get; }
    public Guid EndId { get; }
    private readonly Dictionary<(Guid, FlowOutput), Guid> _next;
    private readonly FlowRunScope? _scope;
    private readonly IProgress<FlowNodeRunProgress>? _progress;
    private readonly FlowActionScope _actionScope;
    private readonly FlowExecutionFilter? _executionFilter;
    private readonly FlowGraphState _completionState = new();

    internal FlowExecutionPlan(FlowConfiguration graph, Dictionary<Guid, IFlowAction> actions,
        Dictionary<Guid, FlowActionAttribute> metadata, FlowRunScope? scope, IProgress<FlowNodeRunProgress>? progress,
        FlowActionScope actionScope, FlowExecutionFilter? executionFilter)
    {
        Nodes = graph.Nodes.ToDictionary(n => n.Id); Actions = actions; Metadata = metadata; _scope = scope; _progress = progress;
        _actionScope = actionScope;
        _executionFilter = executionFilter;
        StartId = graph.Nodes.Single(n => n.Kind == FlowNodeKind.Start).Id;
        EndId = graph.Nodes.Single(n => n.Kind == FlowNodeKind.End).Id;
        _next = graph.Connections.ToDictionary(e => (e.SourceId, e.SourceOutput), e => e.TargetId);
    }

    public HashSet<Guid> NormalPath(Guid entry)
    {
        var result = new HashSet<Guid>();
        while (entry != EndId && result.Add(entry) && _next.TryGetValue((entry, FlowOutput.Success), out var next)) entry = next;
        return result;
    }

    public bool ShouldExecute(Guid id)
    {
        var node = Nodes[id];
        return _executionFilter?.ShouldExecute(node) ?? node.IsEnabled();
    }

    /// <summary>在动作资源已退出后处理异常路线；取消始终向外传递。</summary>
    public async Task<Guid> ExecuteNodeAsync(Guid id, IProcessContext source, FlowGraphState state,
        CancellationToken token, Func<IProcessContext, Task>? execute = null)
    {
        await source.WaitIfPausedAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // 在逐点回调之前跳过，避免申请设备、登记导出或校验曲线。
        if (!ShouldExecute(id))
        {
            _progress?.Report(new(id, Nodes[id].Name, FlowNodeRunState.Skipped, TimeSpan.Zero));
            return _next[(id, FlowOutput.Success)];
        }
        var action = Actions[id];
        var context = new FlowNodeExecutionContext(source, action, _scope?.ForNode(), state,
            signal => _progress?.Report(new(id, $"等待：{signal}", FlowNodeRunState.Waiting, TimeSpan.Zero)), id);
        var startedAt = Stopwatch.GetTimestamp();
        FlowOutput output;
        try
        {
            if (execute is null) await action.ExecuteAsync(context, token).ConfigureAwait(false);
            else await execute(context).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (source.IsEndRequested) return EndId;
            output = context.SelectedOutput;
            if (output == FlowOutput.ConditionNotMet && !Metadata[id].IsCondition)
                throw new InvalidOperationException("只有条件节点可以选择不满足出口。");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            // 动作已记录的同一异常直接用于选路。回调或出口检查抛出的异常由执行计划记录。
            if (_progress is { } progress && !ReferenceEquals(context.ReportedFailure, ex))
            {
                var elapsed = TimeSpan.FromSeconds((Stopwatch.GetTimestamp() - startedAt) / (double)Stopwatch.Frequency);
                progress.Report(new(id, Nodes[id].Name, FlowNodeRunState.Failed, elapsed, ex.GetBaseException().Message));
            }
            if (!_next.ContainsKey((id, FlowOutput.Error))) throw;
            state.LastError = ex;
            _completionState.LastError = ex;
            output = FlowOutput.Error;
            source.Log($"节点“{Nodes[id].Name}”发生异常，进入恢复路线：{ex.GetBaseException().Message}", FlowLogLevel.Warning, ex);
        }
        if (output != FlowOutput.Success) state.OnAlternativePath = true;
        if (!_next.TryGetValue((id, output), out var nextId))
            throw new InvalidOperationException($"节点“{Nodes[id].Name}”选择的出口没有连接。");
        return nextId;
    }

    public IFlowAction CreateGraphAction() => new GraphAction(this);
    public IFlowAction CreateCompletionAction() => new CompletionAction(this);

    private sealed class GraphAction(FlowExecutionPlan plan) : IFlowAction
    {
        public string Name => "流程图";
        public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
        {
            var state = new FlowGraphState();
            var preflight = plan._actionScope == FlowActionScope.Preflight;
            var normal = preflight ? null : plan.NormalPath(plan.StartId);
            string? failure = null;
            var id = plan.StartId;
            while (id != plan.EndId && !context.IsEndRequested)
            {
                if (normal?.Contains(id) == true) state.OnAlternativePath = false;
                var current = id;
                id = await plan.ExecuteNodeAsync(current, context, state, cancellationToken).ConfigureAwait(false);
                // 总流程失败后仍可沿连线执行收尾。后续汇合到成功路径也不会放行。
                if (preflight && state.OnAlternativePath && failure is null)
                    failure = state.LastError?.GetBaseException().Message
                        ?? context.GetData<ProductionPreflightData>().ConditionFailure
                        ?? $"节点“{plan.Nodes[current].Name}”条件不满足。";
            }
            if (state.OnAlternativePath && !context.IsEndRequested)
                context.EndFlow(failure ?? (state.LastError is null ? "条件分支结束本轮流程。" : "异常处理路线结束本轮流程。"));
        }
    }

    private sealed class CompletionAction(FlowExecutionPlan plan) : IFlowAction
    {
        public string Name => plan.Nodes[plan.EndId].Name;
        public Task ExecuteAsync(IProcessContext source, CancellationToken token)
        {
            if (!plan.ShouldExecute(plan.EndId))
            {
                plan._progress?.Report(new(plan.EndId, plan.Nodes[plan.EndId].Name, FlowNodeRunState.Skipped, TimeSpan.Zero));
                return Task.CompletedTask;
            }
            var action = plan.Actions[plan.EndId];
            return action.ExecuteAsync(new FlowNodeExecutionContext(source, action, plan._scope?.ForNode(), plan._completionState, nodeId: plan.EndId), token);
        }
    }
}
