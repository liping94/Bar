using System.Text.RegularExpressions;

namespace BarChip.View.Conditions;

/// <summary>Chip 的全局显示偏好；自定义颜色保存 RGB，未测默认沿用主题控件色。</summary>
public sealed record ChipResultColorSettings
{
    public const string DefaultNgColor = "#9E3F46";
    public const string DefaultPassColor = "#28734F";

    /// <summary>null 表示使用主题 ControlBrush，恢复默认后随深浅主题变化。</summary>
    public string? PendingColor { get; init; }
    public string NgColor { get; init; } = DefaultNgColor;
    public string PassColor { get; init; } = DefaultPassColor;

    public bool IsValid() => (PendingColor is null || IsValidColor(PendingColor)) && IsValidColor(NgColor) && IsValidColor(PassColor);

    public static bool IsValidColor(string? value)
        => value is not null && Regex.IsMatch(value, "\\A#[0-9a-fA-F]{6}\\z");
}
