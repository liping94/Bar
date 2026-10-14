using System.Text;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>
/// 支持 TSP 脚本的源表基类。
/// </summary>
public abstract class TspInstrumentBase : SourceMeter
{
    private const string ScriptHeader = "loadandrunscript testScript";
    private const string ScriptFooter = "endscript";

    protected TspInstrumentBase(InstrumentOptions options)
        : base(options)
    {
    }

    protected TspInstrumentBase(ICommunication communication)
        : base(communication)
    {
    }

    /// <summary>
    /// 获取 TSP 操作异常时的通知回调。
    /// </summary>
    public Action<OutputInfo>? Output { get; set; }

    internal void ExecuteTspScript(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var builder = new StringBuilder();
        builder.AppendLine(ScriptHeader);
        foreach (var line in lines)
        {
            if (!string.IsNullOrWhiteSpace(line))
                builder.AppendLine(line.TrimEnd('\r', '\n'));
        }

        builder.Append(ScriptFooter);
        ExecuteCommand(builder.ToString());
    }

    internal string DescribeTspError(Exception exception)
    {
        try
        {
            var response = QueryCommand("print(errorqueue.next())");
            return response.StartsWith("0", StringComparison.Ordinal)
                ? exception.Message
                : $"仪表错误: {response}";
        }
        catch
        {
            return exception.Message;
        }
    }

    internal void Publish(OutputInfo outputInfo) => Output?.Invoke(outputInfo);
}

internal interface ITspCommandExecutor : ICommandExecutor
{
    void ExecuteScript(IEnumerable<string> lines);

    string DescribeError(Exception error);

    void Publish(OutputInfo outputInfo);
}

internal sealed class TspCommandExecutor(TspInstrumentBase instrument) : ITspCommandExecutor
{
    private readonly TspInstrumentBase _instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));

    public void Execute(string command) => _instrument.ExecuteCommand(command);

    public void ExecuteScript(IEnumerable<string> lines) => _instrument.ExecuteTspScript(lines);

    public string Query(string command) => _instrument.QueryCommand(command);

    public string Read() => _instrument.ReadCommand();

    public string DescribeError(Exception error) => _instrument.DescribeTspError(error);

    public void Publish(OutputInfo outputInfo) => _instrument.Publish(outputInfo);
}
