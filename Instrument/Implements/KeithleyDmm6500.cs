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
    /// <param name="options">配置选项。</param>
    public KeithleyDmm6500(InstrumentOptions options)
        : base(options, "dmm6500")
    {
    }

    /// <summary>
    /// 初始化 KeithleyDmm6500 实例。
    /// </summary>
    /// <param name="communication">仪器通信连接。</param>
    internal KeithleyDmm6500(ICommunication communication)
        : base(communication, "dmm6500")
    {
    }
}
