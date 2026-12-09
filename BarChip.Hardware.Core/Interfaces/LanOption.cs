using BarChip.Hardware.Core.Implements;

namespace BarChip.Hardware.Core.Interfaces;

/// <summary>TCP Socket 连接配置。</summary>
public sealed class LanOption : InstrumentOption
{
    /// <summary>设备 IP 地址或主机名。</summary>
    public string IpAddress { get; init; } = "";

    /// <summary>设备通信端口，必须明确填写。</summary>
    public int Port { get; init; }

    /// <summary>可选的 Dead Socket Termination（DST）端口，例如 Keithley 2600B 的 5030 端口；连接失败时用于触发释放僵死会话。</summary>
    public int? DeadSocketTerminationPort { get; init; }

    public override InstrumentConnectionMode ConnectionMode => InstrumentConnectionMode.Tcp;

    protected internal override ICommunication CreateCommunication() => new TcpCommunication(this);
}
