using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>Keithley DMM6500 数字万用表，支持外部触发数字化采集。</summary>
[HardwareModel("keithley.dmm6500", "Keithley DMM6500",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib,
        InstrumentConnectionMode.Vxi11, InstrumentConnectionMode.UsbTmc])]
public sealed class KeithleyDmm6500 : ScpiTriggeredDigitalMultimeter
{
    /// <summary>Keithley DMM6500 能力描述。</summary>
    public static DigitalMultimeterCapabilities ModelCapabilities { get; } =
        DigitalMultimeterCapabilities.ForDriver<KeithleyDmm6500>(DigitalMultimeterModel.KeithleyDmm6500) with
        {
            SupportsTriggeredDigitizer = true,
            IsDualModuleChassis = false
        };

    /// <summary>使用通信配置创建 DMM6500。</summary>
    /// <param name="options">设备连接配置。</param>
    public KeithleyDmm6500(InstrumentOption options) : base(options, "dmm6500") { }

    /// <inheritdoc />
    public override DigitalMultimeterCapabilities Capabilities => ModelCapabilities;

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("DMM6500", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的万用表为 Keithley DMM6500，实际设备为 {identity}。");
    }
}
