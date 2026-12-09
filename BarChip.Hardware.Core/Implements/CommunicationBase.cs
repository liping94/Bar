using System.Diagnostics;
using System.Net.Sockets;
using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware.Core.Implements;

/// <summary>统一物理会话的状态、互斥和故障清理。</summary>
public abstract class CommunicationBase : ICommunication
{
    private volatile CommunicationState _state;
    protected CommunicationBase(InstrumentOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (option.Timeout <= 0 || option.ConnectTimeout is <= 0)
            throw new ArgumentOutOfRangeException(nameof(option), "通信和连接超时必须大于 0。");
        DefaultTimeout = option.Timeout;
        ConnectTimeout = option.ConnectTimeout ?? option.Timeout;
    }

    public object SyncRoot { get; } = new();
    public int DefaultTimeout { get; }
    protected int ConnectTimeout { get; }
    public CommunicationState State => _state;
    public bool IsConnected => State == CommunicationState.Open;
    public virtual bool SupportsClear => false;
    public event EventHandler<CommunicationStateChanged>? StateChanged;

    public void Open()
    {
        Exception? failure = null;
        lock (SyncRoot)
        {
            CheckUsable();
            if (IsConnected) return;
            try { OpenCore(); _state = CommunicationState.Open; }
            catch (Exception error) { failure = Normalize(error); FaultCore(failure); }
        }
        Notify(failure);
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    public void Close()
    {
        lock (SyncRoot)
        {
            if (State == CommunicationState.Disposed) return;
            try { CloseCore(); }
            finally { if (State != CommunicationState.Faulted) _state = CommunicationState.Closed; }
        }
        Notify(null);
    }

    public void Dispose()
    {
        lock (SyncRoot)
        {
            if (State == CommunicationState.Disposed) return;
            try { CloseCore(); }
            finally { _state = CommunicationState.Disposed; }
        }
        Notify(null);
        GC.SuppressFinalize(this);
    }

    public void Write(byte[] data, int timeoutMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(data);
        Invoke(() => { WriteCore(data, timeoutMilliseconds); return 0; }, timeoutMilliseconds);
    }

    public CommunicationReadResult Read(byte[] buffer, int offset, int count,
        int timeoutMilliseconds, byte? textTerminator = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (offset < 0 || count <= 0 || offset > buffer.Length - count)
            throw new ArgumentOutOfRangeException(nameof(count));
        return Invoke(() =>
        {
            var result = ReadCore(buffer, offset, count, timeoutMilliseconds, textTerminator);
            if (result.Count < 0 || result.Count > count || result.Count == 0 && !result.EndOfMessage)
                throw new EndOfStreamException("设备已关闭连接，响应尚未完整接收。");
            return result;
        }, timeoutMilliseconds);
    }

    private T Invoke<T>(Func<T> action, int timeout)
    {
        if (timeout <= 0) throw new ArgumentOutOfRangeException(nameof(timeout));
        Exception? failure = null;
        T result = default!;
        lock (SyncRoot)
        {
            CheckUsable();
            if (!IsConnected) throw new InvalidOperationException("通信连接未打开。");
            try { result = action(); }
            catch (Exception error) { failure = Normalize(error); FaultCore(failure); }
        }
        if (failure is not null)
        {
            Notify(failure);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
        return result;
    }

    public void Fault(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        lock (SyncRoot)
        {
            if (State is CommunicationState.Faulted or CommunicationState.Disposed) return;
            FaultCore(error);
        }
        Notify(error);
    }

    public void Clear(int timeoutMilliseconds)
        => Invoke(() => { ClearCore(timeoutMilliseconds); return 0; }, timeoutMilliseconds);

    private void FaultCore(Exception error)
    {
        _state = CommunicationState.Faulted;
        try { CloseCore(); }
        catch (Exception cleanup) { error.Data["CommunicationCleanupError"] = cleanup; }
    }

    private void CheckUsable()
    {
        if (State == CommunicationState.Disposed) throw new ObjectDisposedException(GetType().Name);
        if (State == CommunicationState.Faulted)
            throw new InvalidOperationException("通信会话已失效，请通过连接所有者创建新会话。");
    }

    private static Exception Normalize(Exception error) =>
        error is SocketException { SocketErrorCode: SocketError.TimedOut }
        || error is IOException { InnerException: SocketException { SocketErrorCode: SocketError.TimedOut } }
            ? new TimeoutException("设备通信超时。", error) : error;

    private void Notify(Exception? error)
    {
        if (StateChanged is not { } handlers) return;
        var args = new CommunicationStateChanged(State, error);
        foreach (EventHandler<CommunicationStateChanged> handler in handlers.GetInvocationList())
        {
            try { handler(this, args); }
            catch (Exception subscriberError) { Trace.TraceError($"通信状态通知失败：{subscriberError}"); }
        }
    }

    protected abstract void OpenCore();
    protected abstract void CloseCore();
    protected abstract void WriteCore(byte[] data, int timeout);
    protected abstract CommunicationReadResult ReadCore(byte[] buffer, int offset, int count,
        int timeout, byte? textTerminator);
    protected virtual void ClearCore(int timeout)
        => throw new NotSupportedException("当前通信传输不支持设备清除（Device Clear）。");
}
