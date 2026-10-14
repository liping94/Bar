using Instrument.Interfaces;
namespace Instrument.Implements;

/// <summary>
/// 仪表统一命令执行实现。
/// </summary>
internal sealed class CommandExecutor(InstrumentBase instrument) : ICommandExecutor
{
    private readonly InstrumentBase _instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));

    public void Execute(string command) => _instrument.ExecuteCommand(command);
    public string Query(string command) => _instrument.QueryCommand(command);
    public string Read() => _instrument.ReadCommand();
}
