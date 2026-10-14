using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// Keithley DMM6500 数字万用表。
/// </summary>
public sealed class KeithleyDmm6500 : ScpiDigitalMultimeter
{
    /// <summary>
    /// 使用通信配置创建 DMM6500。
    /// </summary>
    public KeithleyDmm6500(InstrumentOptions options)
        : base(options, "dmm6500")
    {
    }

    internal KeithleyDmm6500(ICommunication communication)
        : base(communication, "dmm6500")
    {
    }
}
