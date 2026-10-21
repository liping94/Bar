namespace Instrument.Interfaces;

/// <summary>VISA 串口会话的参数，枚举名称与 VISA 的串口属性对应。</summary>
public sealed class SerialCommunicationOptions
{
    public int BaudRate { get; init; } = 9600;
    public short DataBits { get; init; } = 8;
    public string Parity { get; init; } = "None";
    public string StopBits { get; init; } = "One";
    public string FlowControl { get; init; } = "None";
}
