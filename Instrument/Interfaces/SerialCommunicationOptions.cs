namespace Instrument.Interfaces;

/// <summary>
/// VISA 串口会话的参数，枚举名称与 VISA 的串口属性对应。
/// </summary>
public sealed class SerialCommunicationOptions
{
    /// <summary>
    /// 串口波特率。
    /// </summary>
    public int BaudRate { get; init; } = 9600;
    /// <summary>
    /// 串口数据位数。
    /// </summary>
    public short DataBits { get; init; } = 8;
    /// <summary>
    /// 串口校验方式。
    /// </summary>
    public string Parity { get; init; } = "None";
    /// <summary>
    /// 串口停止位。
    /// </summary>
    public string StopBits { get; init; } = "One";
    /// <summary>
    /// 流程控制设置。
    /// </summary>
    public string FlowControl { get; init; } = "None";
}
