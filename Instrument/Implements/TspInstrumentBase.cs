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

    /// <summary>
    /// 初始化 TspInstrumentBase 实例。
    /// </summary>
    /// <param name="options">配置选项。</param>
    protected TspInstrumentBase(InstrumentOptions options)
        : base(options)
    {
    }

    /// <summary>
    /// 初始化 TspInstrumentBase 实例。
    /// </summary>
    /// <param name="communication">仪器通信连接。</param>
    protected TspInstrumentBase(ICommunication communication)
        : base(communication)
    {
    }

    /// <summary>
    /// 获取 TSP 操作异常时的通知回调。
    /// </summary>
    public Action<OutputInfo>? Output { get; set; }

    /// <summary>
    /// 执行TSP 控制脚本。
    /// </summary>
    /// <param name="lines">待处理的文本行集合。</param>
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

    /// <summary>
    /// 将 TSP 错误转换为可读说明。
    /// </summary>
    /// <param name="exception">本次操作的异常。</param>
    /// <returns>TSP 错误的可读说明。</returns>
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

    /// <summary>
    /// 发布设备执行产生的消息。
    /// </summary>
    /// <param name="outputInfo">待发布的仪器操作状态及错误消息。</param>
    internal void Publish(OutputInfo outputInfo) => Output?.Invoke(outputInfo);
}

internal interface ITspCommandExecutor : ICommandExecutor
{
    /// <summary>
    /// 执行节点使用的 C# 脚本文本。
    /// </summary>
    /// <param name="lines">待处理的文本行集合。</param>
    void ExecuteScript(IEnumerable<string> lines);

    /// <summary>
    /// 将设备错误转换为可读说明。
    /// </summary>
    /// <param name="error">错误信息。</param>
    /// <returns>设备错误的可读说明。</returns>
    string DescribeError(Exception error);

    /// <summary>
    /// 发布设备执行产生的消息。
    /// </summary>
    /// <param name="outputInfo">待发布的仪器操作状态及错误消息。</param>
    void Publish(OutputInfo outputInfo);
}

/// <summary>
/// 初始化 TspCommandExecutor 实例。
/// </summary>
/// <param name="instrument">仪器实例。</param>
internal sealed class TspCommandExecutor(TspInstrumentBase instrument) : ITspCommandExecutor
{
    private readonly TspInstrumentBase _instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));

    /// <summary>
    /// 执行当前操作。
    /// </summary>
    /// <param name="command">执行命令。</param>
    public void Execute(string command) => _instrument.ExecuteCommand(command);

    /// <summary>
    /// 执行节点使用的 C# 脚本文本。
    /// </summary>
    /// <param name="lines">待处理的文本行集合。</param>
    public void ExecuteScript(IEnumerable<string> lines) => _instrument.ExecuteTspScript(lines);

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

    /// <summary>
    /// 将设备错误转换为可读说明。
    /// </summary>
    /// <param name="error">错误信息。</param>
    /// <returns>设备错误的可读说明。</returns>
    public string DescribeError(Exception error) => _instrument.DescribeTspError(error);

    /// <summary>
    /// 发布设备执行产生的消息。
    /// </summary>
    /// <param name="outputInfo">待发布的仪器操作状态及错误消息。</param>
    public void Publish(OutputInfo outputInfo) => _instrument.Publish(outputInfo);
}
