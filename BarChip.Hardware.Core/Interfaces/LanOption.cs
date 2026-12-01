using BarChip.Hardware.Core.Implements;

namespace BarChip.Hardware.Core.Interfaces;

/// <summary>TCP Socket 连接配置。</summary>
public sealed class LanOption : InstrumentOption
{
    /// <summary>设备 IP 地址或主机名。</summary>
    public string IpAddress { get; init; } = "";

    /// <summary>设备通信端口，必须明确填写。</summary>
    public int Port { get; init; }

    public override InstrumentConnectionMode ConnectionMode => InstrumentConnectionMode.Tcp;

    protected internal override ICommunication CreateCommunication() => new TcpCommunication(this);
}
