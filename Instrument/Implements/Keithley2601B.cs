using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>单通道 Keithley 2601B 源表驱动，使用 Series 2600B 的常规 TSP 源、测量与触发模型。</summary>
[HardwareModel("keithley.2601b", "Keithley 2601B", PhysicalChannelCount = 1,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11, InstrumentConnectionMode.UsbTmc])]
public sealed class Keithley2601B : Keithley2600BSourceMeterBase
{
    /// <summary>Keithley 2601B 能力描述。</summary>
    public static SourceMeterCapabilities ModelCapabilities { get; } =
        SourceMeterCapabilities.ForDriver<Keithley2601B>(SourceMeterModel.Keithley2601B) with
        {
            SupportsDcSource = true,
            SupportsPointMeasurement = true,
            SupportsPulseOutput = true,
            SupportsSweep = true,
            SupportsFastPulseSweep = false,
            ChannelProtocolImplemented = true
        };

    /// <summary>使用已配置的连接创建 Keithley 2601B 驱动，并将物理通道 1 登记为 TSP 通道 <c>smua</c>。</summary>
    /// <param name="options">设备连接配置。</param>
    public Keithley2601B(InstrumentOption options) : base(options)
    {
        ChannelA = new TspSmuChannel(this, 1, "a", "smua");
        RegisterChannel(ChannelA);
    }

    /// <inheritdoc />
    public override SourceMeterCapabilities Capabilities => ModelCapabilities;

    /// <summary>仪器唯一的源测通道，对应物理通道号 1。</summary>
    public TspSmuChannel ChannelA { get; }

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("2601B", StringComparison.OrdinalIgnoreCase)
            || identity.Contains("PULSE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的源表为 Keithley 2601B，实际设备为 {identity}。");
    }
}
