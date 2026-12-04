namespace BarChip.Common.Models;

/// <summary>统一声明公共信息、测试条件和实测字段的模板身份与显示信息。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class DataFieldAttribute(string id, string displayName) : Attribute
{
    public string Id { get; } = id;
    public string DisplayName { get; } = string.IsNullOrWhiteSpace(displayName)
        ? throw new ArgumentException("字段显示名称不能为空。", nameof(displayName)) : displayName;
    public string Unit { get; set; } = "";
    public string? CsvHeader { get; set; }
    public string DefaultHeader => CsvHeader ?? DisplayName;

    /// <summary>数值实测字段默认进入合格和分档候选。</summary>
    public bool UseInRules { get; set; } = true;
}
