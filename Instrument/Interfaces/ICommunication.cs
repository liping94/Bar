namespace Instrument.Interfaces;

/// <summary>
/// 仪表通信接口，只负责字符串的发送和接收。
/// </summary>
public interface ICommunication : IDisposable
{
    /// <summary>
    /// 获取当前通信连接是否已打开。
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// 打开通信连接。
    /// </summary>
    void Open();

    /// <summary>
    /// 关闭通信连接。
    /// </summary>
    void Close();

    /// <summary>
    /// 写入一条命令文本。
    /// </summary>
    /// <param name="command">要发送到仪表的完整命令文本。</param>
    void Write(string command);

    /// <summary>
    /// 读取一条响应文本。
    /// </summary>
    /// <returns>仪表返回的响应文本。</returns>
    string Read();

    /// <summary>
    /// 写入一条命令并读取响应。
    /// </summary>
    /// <param name="command">要发送到仪表的完整查询命令。</param>
    /// <returns>仪表返回的响应文本。</returns>
    string Query(string command);
    
}
