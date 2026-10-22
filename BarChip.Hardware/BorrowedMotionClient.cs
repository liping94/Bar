using TcpCommunication;

namespace BarChip.Hardware;

/// <summary>仅在当前设备 lease 内有效；释放借用对象不会关闭共享客户端。</summary>
internal sealed class BorrowedMotionClient : ITcpCommunicationClient
{
    private readonly ITcpCommunicationClient _inner;
    private bool _disposed;
    public BorrowedMotionClient(ITcpCommunicationClient inner)
    { _inner = inner; _inner.ConnectionStateChanged += OnStateChanged; }
    public TcpConnectionState State => _disposed ? TcpConnectionState.Disposed : _inner.State;
    public bool IsConnected => !_disposed && _inner.IsConnected;
    public event EventHandler<TcpConnectionStateChangedEventArgs>? ConnectionStateChanged;
    private void OnStateChanged(object? sender, TcpConnectionStateChangedEventArgs args)
        => ConnectionStateChanged?.Invoke(this, args);
    private void Check()
    { if (_disposed) throw new ObjectDisposedException(nameof(BorrowedMotionClient), "设备使用权已释放。"); }
    public Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        Check(); cancellationToken.ThrowIfCancellationRequested();
        if (!IsConnected) throw new InvalidOperationException("共享运控连接未打开，请通过硬件配置连接设备。");
        return Task.CompletedTask;
    }
    public Task<TResponse> SendAndWaitAsync<TRequest, TResponse>(TRequest request, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    { Check(); return _inner.SendAndWaitAsync<TRequest, TResponse>(request, timeout, cancellationToken); }
    public Task<Guid> SendWithoutWaitingAsync<TRequest, TResponse>(TRequest request, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    { Check(); return _inner.SendWithoutWaitingAsync<TRequest, TResponse>(request, timeout, cancellationToken); }
    public Task<TResponse> WaitResponseAsync<TResponse>(Guid taskId, CancellationToken cancellationToken = default)
    { Check(); return _inner.WaitResponseAsync<TResponse>(taskId, cancellationToken); }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _inner.ConnectionStateChanged -= OnStateChanged;
        ConnectionStateChanged = null;
    }
}
