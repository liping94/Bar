namespace BarChip.Common.Models;

/// <summary>统一声明公共信息、测试条件和实测字段的显示名称、单位与 CSV 默认表头；字段标识统一使用属性名。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class DataFieldAttribute(string displayName, string unit = "") : Attribute
{
    public string DisplayName { get; } = string.IsNullOrWhiteSpace(displayName)
        ? throw new ArgumentException("字段显示名称不能为空。", nameof(displayName)) : displayName;
    public string Unit { get; set; } = unit ?? "";
    public string? CsvHeader { get; set; }
    public string DefaultHeader => CsvHeader ?? DisplayName;

    /// <summary>数值实测字段默认进入合格和分档候选。</summary>
    public bool UseInRules { get; set; } = true;
}
