using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

/// <summary>Keithley DMM6500 数字万用表，支持外部触发数字化采集。</summary>
[HardwareModel("keithley.dmm6500", "Keithley DMM6500",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11])]
public sealed class KeithleyDmm6500 : ScpiTriggeredDigitalMultimeter
{
    /// <summary>使用通信配置创建 DMM6500。</summary>
    public KeithleyDmm6500(InstrumentOption options) : base(options, "dmm6500") { }
}
