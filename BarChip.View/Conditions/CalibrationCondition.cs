using BarChip.Common.Models;
using Newtonsoft.Json;

namespace BarChip.View.Conditions;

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
    /// 按光谱点标识保存的波长偏移量。
    /// </summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public Dictionary<Guid, double> WavelengthOffsets { get; set; } = new();

    // Read the previous fixed slots once; all new values use stable spectral point IDs.
    /// <summary>
    /// 旧版按位置保存的波长偏移量。
    /// </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<int, double>? LegacyWavelengthOffsets { get; set; }
    /// <summary>
    /// 旧版第一个波长偏移量。
    /// </summary>
    [JsonProperty("Wavelength1")] private double Legacy1 { set => Legacy(0, value); }
    /// <summary>
    /// 旧版第二个波长偏移量。
    /// </summary>
    [JsonProperty("Wavelength2")] private double Legacy2 { set => Legacy(1, value); }
    /// <summary>
    /// 旧版第三个波长偏移量。
    /// </summary>
    [JsonProperty("Wavelength3")] private double Legacy3 { set => Legacy(2, value); }
    /// <summary>
    /// 旧版第四个波长偏移量。
    /// </summary>
    [JsonProperty("Wavelength4")] private double Legacy4 { set => Legacy(3, value); }
    /// <summary>
    /// 旧版第五个波长偏移量。
    /// </summary>
    [JsonProperty("Wavelength5")] private double Legacy5 { set => Legacy(4, value); }
    /// <summary>
    /// 读取旧版波长槽位的校准值。
    /// </summary>
    /// <param name="index">从零开始的索引。</param>
    /// <param name="value">待处理的值。</param>
    private void Legacy(int index, double value) => (LegacyWavelengthOffsets ??= new())[index] = value;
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
    /// 规范化按光谱点标识保存的波长偏移量。
    /// </summary>
    /// <param name="points">测量点集合。</param>
    public void NormalizeWavelengthOffsets(IReadOnlyList<ConditionBaseItem> points)
    {
        WavelengthOffsets ??= new();
        var ids = points.Select(p => p.PointId).ToHashSet();
        foreach (var stale in WavelengthOffsets.Keys.Where(id => !ids.Contains(id)).ToArray()) WavelengthOffsets.Remove(stale);
        for (var i = 0; i < points.Count; i++)
            WavelengthOffsets.TryAdd(points[i].PointId, LegacyWavelengthOffsets?.GetValueOrDefault(i) ?? 0);
        if (points.Count > 0) LegacyWavelengthOffsets = null;
    }
    /// <summary>
    /// 复制当前对象及其配置。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public CalibrationCondition Clone()
    {
        var clone = (CalibrationCondition)MemberwiseClone();
        clone.WavelengthOffsets = new(WavelengthOffsets ?? new());
        clone.LegacyWavelengthOffsets = LegacyWavelengthOffsets is null ? null : new(LegacyWavelengthOffsets);
        return clone;
    }
}
