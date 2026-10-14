namespace Instrument.Interfaces;

/// <summary>
/// 所有可连接仪表的公共能力。
/// </summary>
public interface IInstrument : IDisposable
{
    /// <summary>
    /// 获取通信连接是否已经打开。
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// 获取原始仪表命令执行入口。
    /// </summary>
    ICommandExecutor Commands { get; }

    /// <summary>
    /// 打开仪表通信连接。
    /// </summary>
    void Open();

    /// <summary>
    /// 关闭仪表通信连接。
    /// </summary>
    void Close();
}
