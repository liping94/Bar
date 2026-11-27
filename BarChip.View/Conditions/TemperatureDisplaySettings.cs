using System.Text.RegularExpressions;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

/// <summary>温度在界面中的显示设置，独立于流程共用的温控参数。</summary>
public sealed class TemperatureDisplaySettings : BindableBase
{
    public const string DefaultDisplayColor = "#65D9AC";

    /// <summary>首页工位卡片实际温度文字使用的不透明 #RRGGBB 颜色。</summary>
    public string DisplayColor { get; set => SetProperty(ref field, value); } = DefaultDisplayColor;

    /// <summary>只允许六位十六进制颜色，避免不透明度影响温度读数的可读性。</summary>
    public static bool IsValidColor(string? value)
        => value is not null && Regex.IsMatch(value, "\\A#[0-9a-fA-F]{6}\\z");
}
