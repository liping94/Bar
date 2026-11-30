namespace BarChip.Flow.Runtime;

/// <summary>
/// 节点试运行状态，不写入流程配置。
/// </summary>
public enum FlowNodeRunState { None, Pending, Running, Completed, Failed, Cancelled, NotExecuted, Waiting, Skipped, ConditionNotMet }

/// <summary>
/// 单个流程节点的运行状态通知。
/// </summary>
/// <param name="NodeId">流程节点标识。</param>
/// <param name="Name">名称。</param>
/// <param name="State">运行状态。</param>
/// <param name="Elapsed">本次执行耗时。</param>
/// <param name="Error">错误信息。</param>
public sealed record FlowNodeRunProgress(Guid NodeId, string Name, FlowNodeRunState State,
    TimeSpan Elapsed, string? Error = null);

/// <summary>
/// 通用流程的独立调试字典；未提供业务数据或宿主回退工厂时使用。
/// </summary>
public sealed class FlowDebugData : Dictionary<string, object?> { }

public interface IFlowRunDataFactory
{
    /// <summary>
    /// 每次运行必须返回新实例；Action 可通过 Context.GetData&lt;T&gt; 获取。
    /// </summary>
    /// <returns>供本次流程独立使用的业务数据对象。</returns>
    object CreateData();
}
