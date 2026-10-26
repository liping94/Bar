using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

public enum TemperatureControlMode { Controlled, Uncontrolled }

/// <summary>当前工位的温控设置及首页实际温度文字颜色；设置本身不操作设备。</summary>
public sealed class TemperatureCondition : BindableBase
{
    public const string DefaultDisplayColor = "#65D9AC";

    public TemperatureControlMode Mode { get; set => SetProperty(ref field, value); }
    public double? TargetTemperature { get; set => SetProperty(ref field, value); } = 25;
    /// <summary>相对目标温度的下限偏差，单位 ℃。</summary>
    public double? LowerTolerance { get; set => SetProperty(ref field, value); } = -1;
    /// <summary>相对目标温度的上限偏差，单位 ℃。</summary>
    public double? UpperTolerance { get; set => SetProperty(ref field, value); } = 1;
    /// <summary>首页工位卡片实际温度文字使用的不透明 #RRGGBB 颜色。</summary>
    public string DisplayColor { get; set => SetProperty(ref field, value); } = DefaultDisplayColor;

    [JsonIgnore] public bool IsControlled => Mode == TemperatureControlMode.Controlled;

    public static bool IsValidColor(string? value) => value is not null && Regex.IsMatch(value, "\\A#[0-9a-fA-F]{6}\\z");
    public static bool IsFinite(double? value) => value is double number && double.IsFinite(number);

    public string? GetValidationError()
    {
        if (!Enum.IsDefined(typeof(TemperatureControlMode), Mode)) return "请选择控温或不控温。";
        if (!IsValidColor(DisplayColor)) return "温度显示颜色无效，请重新选择颜色。";
        if (!IsControlled) return null;
        if (!IsFinite(TargetTemperature)) return "目标温度必须是有效数字。";
        if (!IsFinite(LowerTolerance)) return "温度误差下限必须是有效数字。";
        if (!IsFinite(UpperTolerance)) return "温度误差上限必须是有效数字。";
        if (LowerTolerance > UpperTolerance) return "误差上限不能小于下限。";
        if (!IsFinite(TargetTemperature + LowerTolerance) || !IsFinite(TargetTemperature + UpperTolerance))
            return "允许温度范围超出有效数字范围。";
        return null;
    }
}
