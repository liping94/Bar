namespace TcpCommunication;

/// <summary>
/// 表示一次 TCP 请求调用的拦截上下文。 用于日志、耗时统计、追踪和访问控制等横切处理。
/// </summary>
public sealed class TcpInvocationContext
{
    /// <summary>
    /// 初始化 TcpInvocationContext 实例。
    /// </summary>
    /// <param name="taskId">通信任务的标识。</param>
    /// <param name="requestType">请求数据类型。</param>
    /// <param name="responseType">响应数据类型。</param>
    internal TcpInvocationContext(
        Guid taskId,
        Type requestType,
        Type responseType)
    {
        TaskId = taskId;
        RequestType = requestType;
        ResponseType = responseType;
    }

    /// <summary>
    /// 获取当前请求在客户端本地的唯一编号。
    /// </summary>
    public Guid TaskId { get; }

    /// <summary>
    /// 获取请求对象的实际类型。
    /// </summary>
    public Type RequestType { get; }

    /// <summary>
    /// 获取预期响应对象的实际类型。
    /// </summary>
    public Type ResponseType { get; }

    /// <summary>
    /// 获取当前请求是否已经写入底层 TCP 连接。
    /// </summary>
    public bool IsSent { get; internal set; }
}
