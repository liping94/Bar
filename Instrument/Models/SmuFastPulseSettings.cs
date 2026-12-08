namespace Instrument.Models;

/// <summary>专用 Pulser 的有限电流扫描，单点时两个端点须相同。</summary>
/// <param name="StartAmps">第一个脉冲的设定电流，单位 A。</param>
/// <param name="EndAmps">最后一个脉冲的设定电流，单位 A。</param>
/// <param name="PointCount">脉冲数，含起点和终点。</param>
/// <param name="PulseWidth">硬件产生的电流脉宽。</param>
/// <param name="Period">相邻脉冲起点的间隔。</param>
/// <param name="CurrentRangeAmps">脉冲输出和电流采样共用量程，单位 A。</param>
/// <param name="VoltageRangeVolts">电压采样量程，单位 V。</param>
/// <param name="SenseVoltageLimitVolts">Sense 端的保护电压绝对值。</param>
/// <param name="ForceVoltageLimitVolts">Force 端的保护电压绝对值。</param>
/// <param name="MeasurementDelay">从脉冲开始到内部 I/V 采样开始的时间。</param>
/// <param name="MeasurementAperture">内部 I/V 采样的积分窗口，使用时间而非 NPLC。</param>
public sealed record SmuFastPulseSettings(double StartAmps, double EndAmps, int PointCount,
    TimeSpan PulseWidth, TimeSpan Period, double CurrentRangeAmps, double VoltageRangeVolts,
    double SenseVoltageLimitVolts, double ForceVoltageLimitVolts, TimeSpan MeasurementDelay,
    TimeSpan MeasurementAperture)
{
    /// <summary>可选的外部启动输入，以及每个脉冲起点发送的数字触发输出。</summary>
    public SmuTriggerSettings Trigger { get; init; } = new();
}
