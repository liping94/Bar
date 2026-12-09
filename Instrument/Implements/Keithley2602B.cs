using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>双通道 Keithley 2602B 源表驱动，物理通道 1/2 分别映射至 TSP 通道 <c>smua</c> 与 <c>smub</c>。</summary>
[HardwareModel("keithley.2602b", "Keithley 2602B", PhysicalChannelCount = 2,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11, InstrumentConnectionMode.UsbTmc])]
public sealed class Keithley2602B : Keithley2600BSourceMeterBase
{
    /// <summary>Keithley 2602B 能力描述。</summary>
    public static SourceMeterCapabilities ModelCapabilities { get; } =
        SourceMeterCapabilities.ForDriver<Keithley2602B>(SourceMeterModel.Keithley2602B) with
        {
            SupportsDcSource = true,
            SupportsPointMeasurement = true,
            SupportsPulseOutput = true,
            SupportsSweep = true,
            SupportsFastPulseSweep = false,
            ChannelProtocolImplemented = true
        };

    /// <summary>使用已配置的连接创建 Keithley 2602B 驱动，并登记通道 A/B。</summary>
    /// <param name="options">设备连接配置。</param>
    public Keithley2602B(InstrumentOption options) : base(options)
    {
        ChannelA = new TspSmuChannel(this, 1, "a", "smua");
        ChannelB = new TspSmuChannel(this, 2, "b", "smub");
        RegisterChannel(ChannelA);
        RegisterChannel(ChannelB);
    }

    /// <inheritdoc />
    public override SourceMeterCapabilities Capabilities => ModelCapabilities;

    /// <summary>A 通道（<c>smua</c>），对应物理通道号 1。</summary>
    public TspSmuChannel ChannelA { get; }

    /// <summary>B 通道（<c>smub</c>），对应物理通道号 2。</summary>
    public TspSmuChannel ChannelB { get; }

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("2602B", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的源表为 Keithley 2602B，实际设备为 {identity}。");
    }
}
