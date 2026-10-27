using Instrument.Interfaces;

namespace BarChip.Hardware;

/// <summary>
/// 驱动借用通信。Close/Dispose 不拥有底层资源；连接退役后禁止继续发送命令。
/// </summary>
/// <param name="inner">由硬件运行时持有的共享通信连接。</param>
internal sealed class BorrowedCommunication(ICommunication inner) : ICommunication
{
    private volatile bool _retired;
    /// <summary>
    /// 设备是否已连接。
    /// </summary>
    public bool IsConnected => !_retired && inner.IsConnected;
    /// <summary>
    /// 确认借用的共享连接仍处于打开状态。
    /// </summary>
    public void Open()
    {
        if (!IsConnected) throw new InvalidOperationException("共享连接未打开，请通过硬件服务连接设备。");
    }
    /// <summary>
    /// 保留共享连接的打开状态，连接关闭由硬件运行时负责。
    /// </summary>
    public void Close() { }
    /// <summary>
    /// 保留借用的底层连接，资源释放由硬件运行时负责。
    /// </summary>
    public void Dispose() { }
    /// <summary>
    /// 停止向外提供新的通信访问。
    /// </summary>
    public void Retire() => _retired = true;
    /// <summary>
    /// 检查当前对象是否允许继续访问。
    /// </summary>
    private void Check()
    {
        if (_retired) throw new ObjectDisposedException(nameof(BorrowedCommunication), "设备连接已失效。");
    }
    /// <summary>
    /// 通过共享连接发送仪器命令。
    /// </summary>
    /// <param name="command">执行命令。</param>
    public void Write(string command) { Check(); inner.Write(command); }
    /// <summary>
    /// 通过共享连接读取仪器响应。
    /// </summary>
    /// <returns>读取到的设备响应文本。</returns>
    public string Read() { Check(); return inner.Read(); }
    /// <summary>
    /// 通过共享连接发送查询并读取仪器响应。
    /// </summary>
    /// <param name="command">执行命令。</param>
    /// <returns>与查询命令对应的响应文本。</returns>
    public string Query(string command) { Check(); return inner.Query(command); }
}
