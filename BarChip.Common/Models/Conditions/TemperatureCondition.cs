using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum TemperatureControlMode { Controlled, Uncontrolled }

/// <summary>
/// 编辑与运行共用的工位温控业务设置；设置本身不操作设备。
/// </summary>
public sealed class TemperatureCondition : ObservableConfiguration, IConditionValidatable
{
    /// <inheritdoc />
    public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
    {
        if (!Enum.IsDefined(typeof(TemperatureControlMode), Mode))
        {
            yield return new("Temperature", "UiSelectATemperatureControlMode", "请选择控温或不控温。", Field: nameof(Mode));
            yield break;
        }
        if (!IsControlled) yield break;
        if (!IsFinite(TargetTemperature))
            yield return new("Temperature", "UiTargetTemperatureMustBeAValidNumber", "目标温度必须是有效数字。", Field: nameof(TargetTemperature));
        if (!IsFinite(LowerTolerance))
            yield return new("Temperature", "UiLowerTemperatureToleranceMustBeAValidNumber", "温度误差下限必须是有效数字。", Field: nameof(LowerTolerance));
        if (!IsFinite(UpperTolerance))
            yield return new("Temperature", "UiUpperTemperatureToleranceMustBeAValidNumber", "温度误差上限必须是有效数字。", Field: nameof(UpperTolerance));
        if (IsFinite(LowerTolerance) && IsFinite(UpperTolerance) && LowerTolerance > UpperTolerance)
            yield return new("Temperature", "UiUpperToleranceCannotBeLessThanLowerTolerance", "误差上限不能小于下限。", Field: nameof(UpperTolerance));
        if (IsFinite(TargetTemperature) && IsFinite(LowerTolerance) && IsFinite(UpperTolerance)
            && (!IsFinite(TargetTemperature + LowerTolerance) || !IsFinite(TargetTemperature + UpperTolerance)))
            yield return new("Temperature", "UiAllowedTemperatureExceedsTheNumericRange", "允许温度范围超出有效数字范围。");
    }
    /// <summary>
    /// 温度控制模式。
    /// </summary>
    [DataField("Mode", "UiTemperatureMode")]
    public TemperatureControlMode Mode { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 目标温度。
    /// </summary>
    [DataField("TargetTemperature", "UiTargetTemperature", Unit = "°C")]
    public double? TargetTemperature { get; set => SetProperty(ref field, value); } = 25;
    /// <summary>
    /// 相对目标温度的下限偏差，单位 ℃。
    /// </summary>
    [DataField("LowerTolerance", "UiTemperatureLowerTolerance", Unit = "°C")]
    public double? LowerTolerance { get; set => SetProperty(ref field, value); } = -1;
    /// <summary>
    /// 相对目标温度的上限偏差，单位 ℃。
    /// </summary>
    [DataField("UpperTolerance", "UiTemperatureUpperTolerance", Unit = "°C")]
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
