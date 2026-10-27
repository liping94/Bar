namespace Instrument.Interfaces;

/// <summary>
/// 仪表命令执行接口。
/// </summary>
public interface ICommandExecutor
{
    /// <summary>
    /// 写入一条完整命令。
    /// </summary>
    /// <param name="command">要发送到仪表的命令文本。</param>
    void Execute(string command);

    /// <summary>
    /// 写入查询命令并读取响应。
    /// </summary>
    /// <param name="command">要发送到仪表的查询命令。</param>
    /// <returns>仪表返回的文本。</returns>
    string Query(string command);

    /// <summary>
    /// 读取信息
    /// </summary>
    /// <returns>读取到的设备响应文本。</returns>
    string Read();
}
