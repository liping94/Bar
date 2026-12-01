using System.IO.Ports;
using BarChip.Hardware.Core.Implements;

namespace BarChip.Hardware.Core.Interfaces;

/// <summary>COM 串口直连配置，默认 9600 / 8N1，无流控。</summary>
public sealed class SerialOption : InstrumentOption
{
    /// <summary>Windows 串口名称，例如 COM1。</summary>
    public string PortName { get; init; } = "";

    /// <summary>串口波特率。</summary>
    public int BaudRate { get; init; } = 9600;

    /// <summary>数据位数。</summary>
    public int DataBits { get; init; } = 8;

    /// <summary>校验方式。</summary>
    public Parity Parity { get; init; } = Parity.None;

    /// <summary>停止位。</summary>
    public StopBits StopBits { get; init; } = StopBits.One;

    /// <summary>流控方式；RTS/CTS 使用 RequestToSend。</summary>
    public Handshake Handshake { get; init; } = Handshake.None;

    public override InstrumentConnectionMode ConnectionMode => InstrumentConnectionMode.Serial;

    protected internal override ICommunication CreateCommunication() => new SerialCommunication(this);
}
