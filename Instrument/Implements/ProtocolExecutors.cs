using Instrument.Interfaces;
namespace Instrument.Implements;

/// <summary>
/// 仪表统一命令执行实现。
/// </summary>
/// <param name="instrument">仪器实例。</param>
internal sealed class CommandExecutor(InstrumentBase instrument) : ICommandExecutor
{
    private readonly InstrumentBase _instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));

    /// <summary>
    /// 执行当前操作。
    /// </summary>
    /// <param name="command">执行命令。</param>
    public void Execute(string command) => _instrument.ExecuteCommand(command);
    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <param name="command">执行命令。</param>
    /// <returns>与查询命令对应的响应文本。</returns>
    public string Query(string command) => _instrument.QueryCommand(command);
    /// <summary>
    /// 读取指定来源的数据。
    /// </summary>
    /// <returns>读取到的设备响应文本。</returns>
    public string Read() => _instrument.ReadCommand();
}
