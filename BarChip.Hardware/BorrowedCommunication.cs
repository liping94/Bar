using Instrument.Interfaces;

namespace BarChip.Hardware;

/// <summary>驱动借用通信。Close/Dispose 不拥有底层资源；连接退役后禁止继续发送命令。</summary>
internal sealed class BorrowedCommunication(ICommunication inner) : ICommunication
{
    private volatile bool _retired;
    public bool IsConnected => !_retired && inner.IsConnected;
    public void Open()
    {
        if (!IsConnected) throw new InvalidOperationException("共享连接未打开，请通过硬件服务连接设备。");
    }
    public void Close() { }
    public void Dispose() { }
    public void Retire() => _retired = true;
    private void Check()
    {
        if (_retired) throw new ObjectDisposedException(nameof(BorrowedCommunication), "设备连接已失效。");
    }
    public void Write(string command) { Check(); inner.Write(command); }
    public string Read() { Check(); return inner.Read(); }
    public string Query(string command) { Check(); return inner.Query(command); }
}
