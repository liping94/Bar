using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

public enum TemperatureControlMode { Controlled, Uncontrolled }

/// <summary>
/// 当前工位的温控设置及首页实际温度文字颜色；设置本身不操作设备。
/// </summary>
public sealed class TemperatureCondition : BindableBase
{
    public const string DefaultDisplayColor = "#65D9AC";

    /// <summary>
    /// 温度控制模式。
    /// </summary>
    public TemperatureControlMode Mode { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 目标温度。
    /// </summary>
    public double? TargetTemperature { get; set => SetProperty(ref field, value); } = 25;
    /// <summary>
    /// 相对目标温度的下限偏差，单位 ℃。
    /// </summary>
    public double? LowerTolerance { get; set => SetProperty(ref field, value); } = -1;
    /// <summary>
    /// 相对目标温度的上限偏差，单位 ℃。
    /// </summary>
    public double? UpperTolerance { get; set => SetProperty(ref field, value); } = 1;
    /// <summary>
    /// 首页工位卡片实际温度文字使用的不透明 #RRGGBB 颜色。
    /// </summary>
    public string DisplayColor { get; set => SetProperty(ref field, value); } = DefaultDisplayColor;

    /// <summary>
    /// 是否启用温度控制。
    /// </summary>
    [JsonIgnore] public bool IsControlled => Mode == TemperatureControlMode.Controlled;

    /// <summary>
    /// 判断颜色是否为有效的配置颜色。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>颜色是否为有效的配置颜色的判断结果。</returns>
    public static bool IsValidColor(string? value) => value is not null && Regex.IsMatch(value, "\\A#[0-9a-fA-F]{6}\\z");
    /// <summary>
    /// 判断数值是否为有限值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>数值是否为有限值的判断结果。</returns>
    public static bool IsFinite(double? value) => value is double number && double.IsFinite(number);

    /// <summary>
    /// 返回温度参数中首个无效字段的说明。
    /// </summary>
    /// <returns>验证失败的原因；验证通过时为 null。</returns>
    public string? GetValidationError()
    {
        if (!Enum.IsDefined(typeof(TemperatureControlMode), Mode)) return BarChip.Language.LangService.Instance.GetValue("UiSelectATemperatureControlMode");
        if (!IsValidColor(DisplayColor)) return BarChip.Language.LangService.Instance.GetValue("UiInvalidTemperatureColorSelectAnotherColor");
        if (!IsControlled) return null;
        if (!IsFinite(TargetTemperature)) return BarChip.Language.LangService.Instance.GetValue("UiTargetTemperatureMustBeAValidNumber");
        if (!IsFinite(LowerTolerance)) return BarChip.Language.LangService.Instance.GetValue("UiLowerTemperatureToleranceMustBeAValidNumber");
        if (!IsFinite(UpperTolerance)) return BarChip.Language.LangService.Instance.GetValue("UiUpperTemperatureToleranceMustBeAValidNumber");
        if (LowerTolerance > UpperTolerance) return BarChip.Language.LangService.Instance.GetValue("UiUpperToleranceCannotBeLessThanLowerTolerance");
        if (!IsFinite(TargetTemperature + LowerTolerance) || !IsFinite(TargetTemperature + UpperTolerance))
            return BarChip.Language.LangService.Instance.GetValue("UiAllowedTemperatureExceedsTheNumericRange");
        return null;
    }
}
