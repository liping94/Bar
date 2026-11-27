namespace BarChip.Common.Models;

/// <summary>
/// 声明属性可用于 CSV 模板，并提供默认列名、显示说明、单位及稳定标识。
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class CsvTemplateFieldAttribute : Attribute
{
    /// <summary>
    /// 初始化 CsvTemplateFieldAttribute 实例。
    /// </summary>
    /// <param name="name">默认列名或语言资源键。</param>
    public CsvTemplateFieldAttribute(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("导出名称不能为空。", nameof(name));
        Name = name;
    }

    /// <summary>
    /// 默认列名或语言资源键。
    /// </summary>
    public string Name { get; }

    /// <summary>模板中保存的稳定标识；未填写时使用所属模型内的属性路径。</summary>
    public string Id { get; set; } = "";

    /// <summary>字段库显示名称，可使用资源键；未填写时使用 Name。</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>导出选项中显示的单位。</summary>
    public string Unit { get; set; } = "";
}
