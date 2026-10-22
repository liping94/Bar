namespace BarChip.Flow;

/// <summary>节点试运行状态，不写入流程配置。</summary>
public enum FlowNodeRunState { None, Pending, Running, Completed, Failed, Cancelled, NotExecuted }

public sealed record FlowNodeRunProgress(Guid NodeId, string Name, FlowNodeRunState State,
    TimeSpan Elapsed, string? Error = null);

/// <summary>编辑器默认的独立运行数据，可由宿主替换为业务数据类型。</summary>
public sealed class FlowDebugData : Dictionary<string, object?> { }

public interface IFlowRunDataFactory
{
    /// <summary>每次运行必须返回新实例；Action 可通过 Context.GetData&lt;T&gt; 获取。</summary>
    object CreateData();
}
