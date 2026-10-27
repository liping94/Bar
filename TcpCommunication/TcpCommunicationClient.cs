using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using Newtonsoft.Json;

namespace TcpCommunication;

/// <summary>
/// 通用 TCP/IP 通信客户端。 多个线程可以同时提交请求，但只有一个后台工作线程访问 TCP 连接， 因此服务端的响应始终按照请求发送顺序对应。
/// </summary>
public sealed class TcpCommunicationClient : ITcpCommunicationClient
{
    private const int MaximumFrameLength = 1024 * 1024;
    private static readonly TimeSpan CompletedTaskRetention = TimeSpan.FromMinutes(1);

    private readonly TcpCommunicationOptions _options;
    private readonly TcpClientTransport _transport;
    private readonly IReadOnlyList<ITcpInterceptor> _interceptors;
    private readonly Channel<PendingRequest> _requests;
    private readonly ConcurrentDictionary<Guid, PendingRequest> _tasks = new();
    private readonly SemaphoreSlim _connectionGate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _consumerTask;
    private bool _started;
    private bool _disposed;
    private readonly object _stateSync = new();
    private TcpConnectionState _state;
    /// <summary>
    /// 运行状态。
    /// </summary>
    public TcpConnectionState State { get { lock (_stateSync) return _state; } }
    /// <summary>
    /// 设备是否已连接。
    /// </summary>
    public bool IsConnected => State == TcpConnectionState.Connected && _transport.IsConnected;
    public event EventHandler<TcpConnectionStateChangedEventArgs>? ConnectionStateChanged;

    /// <summary>
    /// 设置运行状态。
    /// </summary>
    /// <param name="state">运行状态。</param>
    /// <param name="error">错误信息。</param>
    private void SetState(TcpConnectionState state, Exception? error = null)
    {
        lock (_stateSync)
        {
            if (_state == TcpConnectionState.Disposed || _state == state) return;
            _state = state;
        }
        if (ConnectionStateChanged is not { } handlers) return;
        foreach (EventHandler<TcpConnectionStateChangedEventArgs> handler in handlers.GetInvocationList())
        {
            try { handler(this, new TcpConnectionStateChangedEventArgs(state, error)); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError($"TCP 状态通知失败：{ex}"); }
        }
    }

    /// <summary>
    /// 创建 TCP/IP 通信客户端。
    /// </summary>
    /// <param name="host">远端服务器地址。</param>
    /// <param name="port">远端服务器端口。</param>
    /// <param name="options">超时与自动重连配置，传入 <see langword="null" /> 时使用默认配置。</param>
    /// <param name="interceptors">可选 AOP 拦截器，按传入顺序执行。</param>
    public TcpCommunicationClient(
        string host,
        int port,
        TcpCommunicationOptions? options = null,
        IEnumerable<ITcpInterceptor>? interceptors = null)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new ArgumentException("远端服务器地址不能为空。", nameof(host));
        }

        if (port < 1 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        _options = options ?? new TcpCommunicationOptions();
        _options.Validate();
        _transport = new TcpClientTransport(host, port);
        _interceptors = interceptors?.ToArray() ?? Array.Empty<ITcpInterceptor>();
        _requests = Channel.CreateBounded<PendingRequest>(
            new BoundedChannelOptions(1024)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });
    }

    /// <summary>
    /// 建立设备通信连接。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _connectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (!_transport.IsConnected)
            {
                SetState(TcpConnectionState.Connecting);
                await ConnectTransportAsync(cancellationToken).ConfigureAwait(false);
            }

            SetState(TcpConnectionState.Connected);
            _started = true;
            if (_consumerTask == null || _consumerTask.IsCompleted)
            {
                _consumerTask = ConsumeAsync(_shutdown.Token);
            }
        }
        catch (OperationCanceledException)
        {
            SetState(TcpConnectionState.Disconnected);
            throw;
        }
        catch (Exception ex)
        {
            SetState(TcpConnectionState.Failed, ex);
            throw;
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    /// <summary>
    /// 发送设备请求并等待对应响应。
    /// </summary>
    /// <param name="request">设备请求。</param>
    /// <param name="timeout">超时时间。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回与当前请求标识对应的设备响应。</returns>
    public async Task<TResponse> SendAndWaitAsync<TRequest, TResponse>(
        TRequest request,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var taskId = await SendWithoutWaitingAsync<TRequest, TResponse>(
                request,
                timeout,
                cancellationToken)
            .ConfigureAwait(false);

        return await WaitResponseAsync<TResponse>(taskId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 建立或恢复底层 TCP 传输连接。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task ConnectTransportAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        timeout.CancelAfter(_options.DefaultTimeout);
        try { await _transport.ConnectAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && !_shutdown.IsCancellationRequested)
        { throw new TimeoutException("建立 TCP 连接超时。"); }
    }

    /// <summary>
    /// 发送设备请求并返回可供后续等待的任务标识。
    /// </summary>
    /// <param name="request">设备请求。</param>
    /// <param name="timeout">超时时间。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回本次请求或对象的稳定标识。</returns>
    public async Task<Guid> SendWithoutWaitingAsync<TRequest, TResponse>(
        TRequest request,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();
        EnsureStarted();

        var requestTimeout = timeout ?? _options.DefaultTimeout;
        if (requestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout),
                "请求超时时间必须大于零。");
        }

        var pending = new PendingRequest(
            Guid.NewGuid(),
            Serialize(request),
            typeof(TRequest),
            typeof(TResponse),
            requestTimeout,
            cancellationToken);

        if (!_tasks.TryAdd(pending.TaskId, pending))
        {
            pending.Dispose();
            throw new InvalidOperationException("无法创建重复的客户端任务编号。" );
        }

        try
        {
            await _requests.Writer.WriteAsync(pending, cancellationToken)
                .ConfigureAwait(false);
            return pending.TaskId;
        }
        catch
        {
            _tasks.TryRemove(pending.TaskId, out _);
            pending.Cancel(cancellationToken);
            pending.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 等待设备响应。
    /// </summary>
    /// <param name="taskId">通信任务的标识。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回与当前请求标识对应的设备响应。</returns>
    public async Task<TResponse> WaitResponseAsync<TResponse>(
        Guid taskId,
        CancellationToken cancellationToken = default)
    {
        if (taskId == Guid.Empty)
        {
            throw new ArgumentException("客户端任务编号不能为空。", nameof(taskId));
        }

        if (!_tasks.TryGetValue(taskId, out var pending))
        {
            throw new KeyNotFoundException(
                $"找不到客户端任务编号为 {taskId} 的请求。" );
        }

        if (pending.ResponseType != typeof(TResponse))
        {
            throw new InvalidOperationException(
                $"任务 {taskId} 的响应类型为 {pending.ResponseType.FullName}，" +
                $"不能按 {typeof(TResponse).FullName} 获取。" );
        }

        var result = await TaskCompatibility.WaitAsync(
                pending.Completion.Task,
                cancellationToken)
            .ConfigureAwait(false);
        return (TResponse)result!;
    }

    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SetState(TcpConnectionState.Disposed);
        _shutdown.Cancel();
        _requests.Writer.TryComplete();
        FailAll(new ObjectDisposedException(nameof(TcpCommunicationClient)));
        _ = _transport.DisconnectAsync();
        _transport.Dispose();
        // Connect/消费循环可能仍在等待或释放这些对象，不能在它们退出前销毁。
    }

    /// <summary>
    /// 顺序消费通信队列中的待处理请求。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task ConsumeAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await _requests.Reader.WaitToReadAsync(cancellationToken)
                .ConfigureAwait(false))
            {
                while (_requests.Reader.TryRead(out var pending))
                {
                    if (pending.IsLocallyCompleted)
                    {
                        ScheduleRemoval(pending);
                        continue;
                    }

                    var canContinue = await ProcessAsync(pending, cancellationToken)
                        .ConfigureAwait(false);
                    if (!canContinue)
                    {
                        return;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            if (!_disposed && _consumerTask?.IsCompleted == false)
            {
                _consumerTask = null;
            }
        }
    }

    /// <summary>
    /// 处理一条排队请求的发送和响应等待。
    /// </summary>
    /// <param name="pending">待处理内容。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>处理一条排队请求的发送和响应等待是否成功。</returns>
    private async Task<bool> ProcessAsync(
        PendingRequest pending,
        CancellationToken cancellationToken)
    {
        try
        {
            var context = new TcpInvocationContext(
                pending.TaskId,
                pending.RequestType,
                pending.ResponseType);
            await InvokeInterceptorsAsync(
                    context,
                    () => SendAsync(pending, context, cancellationToken))
                .ConfigureAwait(false);

            if (!context.IsSent)
            {
                throw new InvalidOperationException("拦截器链结束后请求尚未发送。" );
            }
        }
        catch (Exception exception)
        {
            pending.Fail(exception);
            ScheduleRemoval(pending);
            return await ReconnectAfterFailureAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            using var timeout = new CancellationTokenSource(pending.Timeout);
            var readTask = ReadFrameAsync(CancellationToken.None);
            var responseBytes = await TaskCompatibility.WaitAsync(readTask, timeout.Token)
                .ConfigureAwait(false);
            var response = Deserialize(responseBytes, pending.ResponseType);
            pending.Succeed(response);
            ScheduleRemoval(pending);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 旧版 NetworkStream 可能不响应取消令牌，主动断开连接以终止旧读取。
            await _transport.DisconnectAsync().ConfigureAwait(false);
            pending.Fail(new TimeoutException(
                $"客户端任务 {pending.TaskId} 等待响应超时。"));
            ScheduleRemoval(pending);
            return await ReconnectAfterFailureAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            pending.Fail(new TcpConnectionClosedException(
                "接收响应时 TCP 连接中断。",
                exception));
            ScheduleRemoval(pending);
            return await ReconnectAfterFailureAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 将请求内容异步发送到底层连接。
    /// </summary>
    /// <param name="pending">待处理内容。</param>
    /// <param name="context">执行上下文。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task SendAsync(
        PendingRequest pending,
        TcpInvocationContext context,
        CancellationToken cancellationToken)
    {
        var frame = AddLengthPrefix(pending.RequestBytes);
        await _transport.SendAsync(frame, cancellationToken).ConfigureAwait(false);
        pending.MarkSent();
        context.IsSent = true;
    }

    /// <summary>
    /// 在通信失败后按配置尝试重连。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>在通信失败后按配置尝试重连是否成功。</returns>
    private async Task<bool> ReconnectAfterFailureAsync(
        CancellationToken cancellationToken)
    {
        await _connectionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            SetState(TcpConnectionState.Reconnecting);
            await _transport.DisconnectAsync().ConfigureAwait(false);
            Exception? lastException = null;
            for (var attempt = 0; attempt < _options.ReconnectAttempts; attempt++)
            {
                try
                {
                    if (_options.ReconnectDelay > TimeSpan.Zero)
                    {
                        await Task.Delay(_options.ReconnectDelay, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    await ConnectTransportAsync(cancellationToken).ConfigureAwait(false);
                    SetState(TcpConnectionState.Connected);
                    return true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    lastException = exception;
                }
            }

            FailAll(new TcpConnectionClosedException(
                "TCP 自动重连失败，未发送请求已全部结束。",
                lastException));
            _started = false;
            SetState(TcpConnectionState.Failed, lastException);
            return false;
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    /// <summary>
    /// 按顺序调用通信请求拦截器。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="finalHandler">拦截器链末端的处理回调。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task InvokeInterceptorsAsync(
        TcpInvocationContext context,
        Func<Task> finalHandler)
    {
        var index = -1;
        Task NextAsync(TcpInvocationContext nextContext)
        {
            index++;
            return index == _interceptors.Count
                ? finalHandler()
                : _interceptors[index].InvokeAsync(nextContext, NextAsync);
        }

        await NextAsync(context).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取通信数据帧。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>完整的响应消息帧字节。</returns>
    private async Task<byte[]> ReadFrameAsync(CancellationToken cancellationToken)
    {
        var header = new byte[4];
        await ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var length = (header[0] << 24)
            | (header[1] << 16)
            | (header[2] << 8)
            | header[3];
        if (length <= 0 || length > MaximumFrameLength)
        {
            throw new TcpProtocolException($"收到的报文长度 {length} 无效。" );
        }

        var frame = new byte[length];
        await ReadExactlyAsync(frame, cancellationToken).ConfigureAwait(false);
        return frame;
    }

    /// <summary>
    /// 持续读取直到达到指定字节数。
    /// </summary>
    /// <param name="buffer">数据缓冲区。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task ReadExactlyAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        var received = 0;
        while (received < buffer.Length)
        {
            var count = await _transport.ReceiveAsync(
                    buffer,
                    received,
                    buffer.Length - received,
                    cancellationToken)
                .ConfigureAwait(false);
            if (count == 0)
            {
                throw new TcpConnectionClosedException("远端已关闭 TCP 连接。" );
            }

            received += count;
        }
    }

    /// <summary>
    /// 将数据对象转换为持久化或传输内容。
    /// </summary>
    /// <param name="request">设备请求。</param>
    /// <returns>序列化后的文档文本或消息字节。</returns>
    private static byte[] Serialize<TRequest>(TRequest request)
    {
        return Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(request));
    }

    /// <summary>
    /// 将保存的文本或字节还原为数据对象。
    /// </summary>
    /// <param name="response">设备响应。</param>
    /// <param name="responseType">响应数据类型。</param>
    /// <returns>反序列化后的响应对象。</returns>
    private static object? Deserialize(byte[] response, Type responseType)
    {
        try
        {
            return JsonConvert.DeserializeObject(
                Encoding.UTF8.GetString(response),
                responseType);
        }
        catch (Exception exception)
        {
            throw new TcpProtocolException(
                $"响应无法转换为 {responseType.FullName}。",
                exception);
        }
    }

    /// <summary>
    /// 为消息帧添加长度前缀。
    /// </summary>
    /// <param name="frame">通信数据帧。</param>
    /// <returns>包含长度前缀的完整消息帧。</returns>
    private static byte[] AddLengthPrefix(byte[] frame)
    {
        if (frame.Length > MaximumFrameLength)
        {
            throw new TcpProtocolException($"发送报文长度 {frame.Length} 超过限制。" );
        }

        var result = new byte[frame.Length + 4];
        result[0] = (byte)(frame.Length >> 24);
        result[1] = (byte)(frame.Length >> 16);
        result[2] = (byte)(frame.Length >> 8);
        result[3] = (byte)frame.Length;
        Buffer.BlockCopy(frame, 0, result, 4, frame.Length);
        return result;
    }

    /// <summary>
    /// 安排已完成请求的延迟清理。
    /// </summary>
    /// <param name="pending">待处理内容。</param>
    private void ScheduleRemoval(PendingRequest pending)
    {
        _ = RemoveCompletedAsync(pending);
    }

    /// <summary>
    /// 从请求索引中移除已完成的请求。
    /// </summary>
    /// <param name="pending">待处理内容。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task RemoveCompletedAsync(PendingRequest pending)
    {
        await Task.Delay(CompletedTaskRetention).ConfigureAwait(false);
        if (_tasks.TryGetValue(pending.TaskId, out var current)
            && ReferenceEquals(current, pending)
            && _tasks.TryRemove(pending.TaskId, out _))
        {
            pending.Dispose();
        }
    }

    /// <summary>
    /// 将全部未完成请求置为失败。
    /// </summary>
    /// <param name="exception">本次操作的异常。</param>
    private void FailAll(Exception exception)
    {
        foreach (var item in _tasks)
        {
            item.Value.Fail(exception);
            ScheduleRemoval(item.Value);
        }
    }

    /// <summary>
    /// 检查通信客户端是否已启动。
    /// </summary>
    private void EnsureStarted()
    {
        if (!_started)
        {
            throw new InvalidOperationException("请先调用 ConnectAsync 建立 TCP 连接。" );
        }
    }

    /// <summary>
    /// 检查实例是否已释放。
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TcpCommunicationClient));
        }
    }

    private sealed class PendingRequest : IDisposable
    {
        private CancellationTokenRegistration _cancellationRegistration;

        /// <summary>
        /// 初始化 PendingRequest 实例。
        /// </summary>
        /// <param name="taskId">通信任务的标识。</param>
        /// <param name="requestBytes">序列化后的请求字节。</param>
        /// <param name="requestType">请求数据类型。</param>
        /// <param name="responseType">响应数据类型。</param>
        /// <param name="timeout">超时时间。</param>
        /// <param name="cancellationToken">用于取消操作的令牌。</param>
        public PendingRequest(
            Guid taskId,
            byte[] requestBytes,
            Type requestType,
            Type responseType,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            TaskId = taskId;
            RequestBytes = requestBytes;
            RequestType = requestType;
            ResponseType = responseType;
            Timeout = timeout;
            Completion = new TaskCompletionSource<object?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            _cancellationRegistration = cancellationToken.Register(
                () => Completion.TrySetCanceled(cancellationToken));
        }

        /// <summary>
        /// 通信任务的标识。
        /// </summary>
        public Guid TaskId { get; }

        /// <summary>
        /// 序列化后的请求字节。
        /// </summary>
        public byte[] RequestBytes { get; }

        /// <summary>
        /// 请求数据类型。
        /// </summary>
        public Type RequestType { get; }

        /// <summary>
        /// 响应数据类型。
        /// </summary>
        public Type ResponseType { get; }

        /// <summary>
        /// 超时时间。
        /// </summary>
        public TimeSpan Timeout { get; }

        /// <summary>
        /// 等待操作完成的任务。
        /// </summary>
        public TaskCompletionSource<object?> Completion { get; }

        /// <summary>
        /// 当前工位测试是否已完成。
        /// </summary>
        public bool IsLocallyCompleted => Completion.Task.IsCompleted;

        /// <summary>
        /// 保留发送完成的通知入口，当前不修改请求状态。
        /// </summary>
        public void MarkSent()
        {
        }

        /// <summary>
        /// 以收到的响应完成待处理请求。
        /// </summary>
        /// <param name="response">设备响应。</param>
        public void Succeed(object? response)
        {
            Completion.TrySetResult(response);
        }

        /// <summary>
        /// 结束待处理请求并报告异常。
        /// </summary>
        /// <param name="exception">本次操作的异常。</param>
        public void Fail(Exception exception)
        {
            Completion.TrySetException(exception);
        }

        /// <summary>
        /// 取消当前操作。
        /// </summary>
        /// <param name="cancellationToken">用于取消操作的令牌。</param>
        public void Cancel(CancellationToken cancellationToken)
        {
            Completion.TrySetCanceled(cancellationToken);
        }

        /// <summary>
        /// 释放当前实例使用的资源。
        /// </summary>
        public void Dispose()
        {
            _cancellationRegistration.Dispose();
        }
    }
}
