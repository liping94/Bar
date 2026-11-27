namespace BarChip.Common.Models.Conditions;

public enum CalibrationMode { Continuous, Pulse }
public enum CalibrationCoupling { IntegratingSphere, Pd }

/// <summary>
/// 随测试型号保存的工位校准配置，不生成模拟设备读数。
/// </summary>
public sealed class CalibrationCondition
{
    /// <summary>
    /// 前光功率校准系数。
    /// </summary>
    public double FrontCoefficient { get; set; } = 1;
    /// <summary>
    /// 背光功率校准系数。
    /// </summary>
    public double BackCoefficient { get; set; } = 1;
    /// <summary>
    /// 电压校准系数。
    /// </summary>
    public double VoltageCoefficient { get; set; } = 1;
    /// <summary>
    /// 阈值电流偏移量。
    /// </summary>
    public double ThresholdOffset { get; set; }
    /// <summary>
    /// 电阻偏移量。
    /// </summary>
    public double ResistanceOffset { get; set; }
    /// <summary>
    /// 校准使用的采样时序模式。
    /// </summary>
    public CalibrationMode Mode { get; set; }
    /// <summary>
    /// 耦合方式。
    /// </summary>
    public CalibrationCoupling Coupling { get; set; }
    /// <summary>
    /// 校准使用的源输出电流。
    /// </summary>
    public double Current { get; set; }
    /// <summary>
    /// 连续输出周期。
    /// </summary>
    public double ContinuousPeriod { get; set; } = 2000;
    /// <summary>
    /// 缓冲时间。
    /// </summary>
    public double BufferTime { get; set; } = 10;
    /// <summary>
    /// 脉冲宽度。
    /// </summary>
    public double PulseWidth { get; set; } = 20;
    /// <summary>
    /// 脉冲周期。
    /// </summary>
    public double PulsePeriod { get; set; } = 200;
    /// <summary>
    /// 采样延迟。
    /// </summary>
    public double SamplingDelay { get; set; } = 1200;
    /// <summary>
    /// 积分时间。
    /// </summary>
    public double IntegrationTime { get; set; } = 600;
    /// <summary>
    /// 前光功率实测值。
    /// </summary>
    public double? FrontMeasured { get; set; }
    /// <summary>
    /// 前光功率标准值。
    /// </summary>
    public double? FrontStandard { get; set; }
    /// <summary>
    /// 背光功率实测值。
    /// </summary>
    public double? BackMeasured { get; set; }
    /// <summary>
    /// 背光功率标准值。
    /// </summary>
    public double? BackStandard { get; set; }
    /// <summary>
    /// 电压实测值。
    /// </summary>
    public double? VoltageMeasured { get; set; }
    /// <summary>
    /// 电压标准值。
    /// </summary>
    public double? VoltageStandard { get; set; }
    /// <summary>
    /// 最近保存的时间。
    /// </summary>
    public DateTimeOffset? SavedAt { get; set; }
    /// <summary>
    /// 复制当前对象及其配置。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public CalibrationCondition Clone() => (CalibrationCondition)MemberwiseClone();
}
