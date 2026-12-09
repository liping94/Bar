using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>单通道 Keithley 2601B-PULSE 源表驱动，同时支持常规 TSP 模式和专用快沿电流脉冲硬件。</summary>
[HardwareModel("keithley.2601b-pulse", "Keithley 2601B-PULSE", PhysicalChannelCount = 1,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11, InstrumentConnectionMode.UsbTmc])]
public sealed class Keithley2601BPulse : Keithley2600BSourceMeterBase
{
    /// <summary>Keithley 2601B-PULSE 能力描述。</summary>
    public static SourceMeterCapabilities ModelCapabilities { get; } =
        SourceMeterCapabilities.ForDriver<Keithley2601BPulse>(SourceMeterModel.Keithley2601BPulse) with
        {
            SupportsDcSource = true,
            SupportsPointMeasurement = true,
            SupportsPulseOutput = true,
            SupportsSweep = true,
            SupportsFastPulseSweep = true,
            ChannelProtocolImplemented = true
        };

    /// <summary>使用已配置的连接创建 Keithley 2601B-PULSE 驱动，并将物理通道 1 登记为具备专用 Pulser 能力的通道 <c>smua</c>。</summary>
    /// <param name="options">设备连接配置。</param>
    public Keithley2601BPulse(InstrumentOption options) : base(options)
    {
        ChannelA = new TspFastPulseChannel(this);
        RegisterChannel(ChannelA);
    }

    /// <inheritdoc />
    public override SourceMeterCapabilities Capabilities => ModelCapabilities;

    /// <summary>仪器唯一的源测通道，对应物理通道号 1。</summary>
    public TspFastPulseChannel ChannelA { get; }

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("2601B-PULSE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的源表为 Keithley 2601B-PULSE，实际设备为 {identity}。");
    }
}
