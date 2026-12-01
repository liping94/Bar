namespace BarChip.Hardware.Core.Interfaces;

/// <summary>
/// 所有可连接仪表的公共能力。
/// </summary>
public interface IInstrument : IDisposable
{
    /// <summary>
    /// 获取通信连接是否已经打开。
    /// </summary>
    bool IsConnected { get; }

    /// <summary>发送命令，不等待响应。</summary>
    void Execute(string command, CommandOptions? options = null);
    /// <summary>原子发送查询并读取一条响应。</summary>
    string Query(string command, CommandOptions? options = null);
    /// <summary>读取响应，不发送命令。</summary>
    string Read(CommandOptions? options = null);

    /// <summary>
    /// 打开仪表通信连接。
    /// </summary>
    void Open();

    /// <summary>
    /// 关闭仪表通信连接。
    /// </summary>
    void Close();
}
