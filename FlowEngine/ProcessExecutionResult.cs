namespace FlowEngine;

/// <summary>
/// 包含一次强类型流程执行的最终结果。
/// </summary>
/// <param name="ProcessName">流程定义名称。</param>
/// <param name="State">运行状态。</param>
/// <param name="StartedAt">执行开始时间。</param>
/// <param name="CompletedAt">执行完成时间。</param>
/// <param name="Data">运行数据。</param>
/// <param name="Error">错误信息。</param>
/// <typeparam name="TData">流程业务数据类型。</typeparam>
public sealed record ProcessExecutionResult<TData>(
    string ProcessName,
    FlowExecutionState State,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    TData Data,
    Exception? Error = null)
    where TData : class
{
    /// <summary>
    /// 流程名称。
    /// </summary>
    public string ProcessName { get; } = ProcessName;

    /// <summary>
    /// 最终执行状态。
    /// </summary>
    public FlowExecutionState State { get; } = State;

    /// <summary>
    /// 开始时间。
    /// </summary>
    public DateTimeOffset StartedAt { get; } = StartedAt;

    /// <summary>
    /// 完成时间。
    /// </summary>
    public DateTimeOffset CompletedAt { get; } = CompletedAt;

    /// <summary>
    /// 流程实例使用的最终业务数据对象。
    /// </summary>
    public TData Data { get; } = Data;

    /// <summary>
    /// 流程失败时的异常。
    /// </summary>
    public Exception? Error { get; } = Error;

    /// <summary>正常提前结束的原因；完整完成、取消及失败时为 null。</summary>
    public string? EndReason { get; init; }
}
