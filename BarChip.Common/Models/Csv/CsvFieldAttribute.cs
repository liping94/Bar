namespace BarChip.Common.Models.Csv;

/// <summary>一个公共字段只在模型属性上声明一次名称、分组和是否为常用字段。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class CsvFieldAttribute(string labelKey, string group = "file", bool basic = false) : Attribute
{
    // 只记录资源键，Common 不读取语言资源；界面层负责显示对应名称。
    public string LabelKey { get; } = labelKey;
    public string Group { get; } = group;
    public bool Basic { get; } = basic;
}
