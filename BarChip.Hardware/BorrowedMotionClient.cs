using TcpCommunication;

namespace BarChip.Hardware;

/// <summary>
/// 仅在当前设备 lease 内有效；释放借用对象不会关闭共享客户端。
/// </summary>
internal sealed class BorrowedMotionClient : ITcpCommunicationClient
{
    private readonly ITcpCommunicationClient _inner;
    private bool _disposed;
    /// <summary>
    /// 初始化 BorrowedMotionClient 实例。
    /// </summary>
    /// <param name="inner">底层对象或原始异常。</param>
    public BorrowedMotionClient(ITcpCommunicationClient inner)
    { _inner = inner; _inner.ConnectionStateChanged += OnStateChanged; }
    /// <summary>
    /// 运行状态。
    /// </summary>
    public TcpConnectionState State => _disposed ? TcpConnectionState.Disposed : _inner.State;
    /// <summary>
    /// 设备是否已连接。
    /// </summary>
    public bool IsConnected => !_disposed && _inner.IsConnected;
    public event EventHandler<TcpConnectionStateChangedEventArgs>? ConnectionStateChanged;
    /// <summary>
    /// 在运行状态变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="args">事件参数。</param>
    private void OnStateChanged(object? sender, TcpConnectionStateChangedEventArgs args)
        => ConnectionStateChanged?.Invoke(this, args);
    /// <summary>
    /// 检查当前对象是否允许继续访问。
    /// </summary>
    private void Check()
    { if (_disposed) throw new ObjectDisposedException(nameof(BorrowedMotionClient), "设备使用权已释放。"); }
    /// <summary>
    /// 建立设备通信连接。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        Check(); cancellationToken.ThrowIfCancellationRequested();
        if (!IsConnected) throw new InvalidOperationException("共享运控连接未打开，请通过硬件配置连接设备。");
        return Task.CompletedTask;
    }
    /// <summary>
    /// 发送设备请求并等待对应响应。
    /// </summary>
    /// <param name="request">设备请求。</param>
    /// <param name="timeout">超时时间。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回与当前请求标识对应的设备响应。</returns>
    public Task<TResponse> SendAndWaitAsync<TRequest, TResponse>(TRequest request, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    { Check(); return _inner.SendAndWaitAsync<TRequest, TResponse>(request, timeout, cancellationToken); }
    /// <summary>
    /// 发送设备请求并返回可供后续等待的任务标识。
    /// </summary>
    /// <param name="request">设备请求。</param>
    /// <param name="timeout">超时时间。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回本次请求或对象的稳定标识。</returns>
    public Task<Guid> SendWithoutWaitingAsync<TRequest, TResponse>(TRequest request, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    { Check(); return _inner.SendWithoutWaitingAsync<TRequest, TResponse>(request, timeout, cancellationToken); }
    /// <summary>
    /// 等待设备响应。
    /// </summary>
    /// <param name="taskId">通信任务的标识。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回与当前请求标识对应的设备响应。</returns>
    public Task<TResponse> WaitResponseAsync<TResponse>(Guid taskId, CancellationToken cancellationToken = default)
    { Check(); return _inner.WaitResponseAsync<TResponse>(taskId, cancellationToken); }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _inner.ConnectionStateChanged -= OnStateChanged;
        ConnectionStateChanged = null;
    }
}
