namespace TcpCommunication;

/// <summary>
/// 定义基于客户端本地任务编号管理请求和响应的 TCP/IP 通信客户端。
/// </summary>
public interface ITcpCommunicationClient : IDisposable
{
    /// <summary>
    /// 最近一次连接或通信操作确认的状态；不主动发送心跳。
    /// </summary>
    TcpConnectionState State { get; }
    /// <summary>
    /// 设备是否已连接。
    /// </summary>
    bool IsConnected { get; }
    event EventHandler<TcpConnectionStateChangedEventArgs>? ConnectionStateChanged;

    /// <summary>
    /// 建立 TCP 连接。
    /// </summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>表示连接过程的异步任务。</returns>
    Task ConnectAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 发送请求并等待强类型响应。
    /// </summary>
    /// <param name="request">强类型请求对象。</param>
    /// <param name="timeout">响应超时时间，未指定时使用客户端默认值。</param>
    /// <param name="cancellationToken">取消当前本地请求的令牌。</param>
    /// <returns>强类型响应对象。</returns>
    /// <typeparam name="TRequest">请求业务类型。</typeparam>
    /// <typeparam name="TResponse">响应业务类型。</typeparam>
    Task<TResponse> SendAndWaitAsync<TRequest, TResponse>(
        TRequest request,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 发送请求后立即返回本地任务编号，不等待响应。 可在其他位置通过该编号获取强类型响应。
    /// </summary>
    /// <param name="request">强类型请求对象。</param>
    /// <param name="timeout">响应超时时间，未指定时使用客户端默认值。</param>
    /// <param name="cancellationToken">取消当前本地请求的令牌。</param>
    /// <returns>仅在客户端本地使用的任务编号。</returns>
    /// <typeparam name="TRequest">请求业务类型。</typeparam>
    /// <typeparam name="TResponse">预期响应业务类型。</typeparam>
    Task<Guid> SendWithoutWaitingAsync<TRequest, TResponse>(
        TRequest request,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 根据客户端本地任务编号获取先前异步发送请求的强类型响应。
    /// </summary>
    /// <param name="taskId">发送时获得的本地任务编号。</param>
    /// <param name="cancellationToken">仅取消当前等待，不取消已发送请求。</param>
    /// <returns>强类型响应对象。</returns>
    /// <typeparam name="TResponse">预期响应业务类型。</typeparam>
    Task<TResponse> WaitResponseAsync<TResponse>(
        Guid taskId,
        CancellationToken cancellationToken = default);
}
