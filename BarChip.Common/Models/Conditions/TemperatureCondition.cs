using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum TemperatureControlMode { Controlled, Uncontrolled }

/// <summary>
/// 编辑与运行共用的工位温控业务设置；设置本身不操作设备。
/// </summary>
public sealed class TemperatureCondition : ObservableConfiguration
{
    /// <summary>
    /// 温度控制模式。
    /// </summary>
    [CsvTemplateField("UiTemperatureMode", Id = "Mode")]
    public TemperatureControlMode Mode { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 目标温度。
    /// </summary>
    [CsvTemplateField("UiTargetTemperature", Id = "TargetTemperature", Unit = "°C")]
    public double? TargetTemperature { get; set => SetProperty(ref field, value); } = 25;
    /// <summary>
    /// 相对目标温度的下限偏差，单位 ℃。
    /// </summary>
    [CsvTemplateField("UiTemperatureLowerTolerance", Id = "LowerTolerance", Unit = "°C")]
    public double? LowerTolerance { get; set => SetProperty(ref field, value); } = -1;
    /// <summary>
    /// 相对目标温度的上限偏差，单位 ℃。
    /// </summary>
    [CsvTemplateField("UiTemperatureUpperTolerance", Id = "UpperTolerance", Unit = "°C")]
    public double? UpperTolerance { get; set => SetProperty(ref field, value); } = 1;
    /// <summary>
    /// 是否启用温度控制。
    /// </summary>
    [JsonIgnore] public bool IsControlled => Mode == TemperatureControlMode.Controlled;

    /// <summary>
    /// 判断数值是否为有限值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>数值是否为有限值的判断结果。</returns>
    public static bool IsFinite(double? value) => value is double number && double.IsFinite(number);

}
