using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware;

/// <summary>转发同一物理会话，借用者不能关闭所有者的连接。</summary>
internal sealed class BorrowedCommunication(ICommunication inner) : ICommunication
{
    private volatile bool _retired;
    public CommunicationState State => _retired ? CommunicationState.Disposed : inner.State;
    public bool IsConnected => !_retired && inner.IsConnected;
    public int DefaultTimeout => inner.DefaultTimeout;
    public object SyncRoot => inner.SyncRoot;
    public bool SupportsClear => !_retired && inner.SupportsClear;
    public event EventHandler<CommunicationStateChanged>? StateChanged
    {
        add => inner.StateChanged += value;
        remove => inner.StateChanged -= value;
    }
    public void Open()
    {
        Check();
        if (!IsConnected) throw new InvalidOperationException("请通过硬件服务连接设备。");
    }
    public void Close() { }
    public void Dispose() { }
    public void Retire() => _retired = true;
    private void Check()
    {
        if (_retired) throw new ObjectDisposedException(nameof(BorrowedCommunication), "设备会话已退役。");
    }
    public void Write(byte[] data, int timeoutMilliseconds) { Check(); inner.Write(data, timeoutMilliseconds); }
    public CommunicationReadResult Read(byte[] buffer, int offset, int count, int timeoutMilliseconds, byte? textTerminator = null)
    { Check(); return inner.Read(buffer, offset, count, timeoutMilliseconds, textTerminator); }
    public void Fault(Exception error) { Check(); inner.Fault(error); }
    public void Clear(int timeoutMilliseconds) { Check(); inner.Clear(timeoutMilliseconds); }
}
