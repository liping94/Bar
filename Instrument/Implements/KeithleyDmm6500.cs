using BarChip.Hardware.Core.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// Keithley DMM6500 数字万用表。
/// </summary>
public sealed class KeithleyDmm6500 : ScpiDigitalMultimeter
{
    /// <summary>
    /// 使用通信配置创建 DMM6500。
    /// </summary>
    /// <param name="options">配置选项。</param>
    public KeithleyDmm6500(InstrumentOption options)
        : base(options, "dmm6500")
    {
    }

}
