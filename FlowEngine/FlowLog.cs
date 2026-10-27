namespace FlowEngine;

/// <summary>
/// 定义流程日志的级别。
/// </summary>
public enum FlowLogLevel
{
    /// <summary>
    /// 详细诊断信息。
    /// </summary>
    Debug,

    /// <summary>
    /// 普通流程信息。
    /// </summary>
    Information,

    /// <summary>
    /// 可能需要关注的情况。
    /// </summary>
    Warning,

    /// <summary>
    /// 发生错误。
    /// </summary>
    Error
}

/// <summary>
/// 表示一条流程或 Action 日志。
/// </summary>
/// <param name="Timestamp">事件发生时间。</param>
/// <param name="Level">日志级别。</param>
/// <param name="Message">提示或日志消息。</param>
/// <param name="Exception">本次操作的异常。</param>
public sealed record FlowLogEntry(
    DateTimeOffset Timestamp,
    FlowLogLevel Level,
    string Message,
    Exception? Exception = null)
{
    /// <summary>
    /// 日志时间。
    /// </summary>
    public DateTimeOffset Timestamp { get; } = Timestamp;

    /// <summary>
    /// 日志级别。
    /// </summary>
    public FlowLogLevel Level { get; } = Level;

    /// <summary>
    /// 日志内容。
    /// </summary>
    public string Message { get; } = Message;

    /// <summary>
    /// 关联的可选异常。
    /// </summary>
    public Exception? Exception { get; } = Exception;
}

/// <summary>
/// 接收流程执行器和 Action 上下文产生的日志。
/// </summary>
public interface IFlowLogger
{
    /// <summary>
    /// 写入一条日志。
    /// </summary>
    /// <param name="entry">要写入的日志。</param>
    void Log(FlowLogEntry entry);
}

/// <summary>
/// 丢弃所有日志的空实现。
/// </summary>
public sealed class NullFlowLogger : IFlowLogger
{
    /// <summary>
    /// 获取共享的空日志实例。
    /// </summary>
    public static NullFlowLogger Instance { get; } = new();

    /// <summary>
    /// 初始化 NullFlowLogger 实例。
    /// </summary>
    private NullFlowLogger()
    {
    }

    /// <summary>
    /// 忽略传入的日志条目。
    /// </summary>
    /// <param name="entry">需要忽略的日志条目。</param>
    public void Log(FlowLogEntry entry)
    {
    }
}
