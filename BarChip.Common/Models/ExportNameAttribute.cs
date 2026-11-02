namespace BarChip.Common.Models;

/// <summary>
/// 声明可导出字段的名称、说明、单位及稳定身份；这些信息独立于 Grade。
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ExportNameAttribute : Attribute
{
    /// <summary>
    /// 初始化 ExportNameAttribute 实例。
    /// </summary>
    /// <param name="name">名称。</param>
    public ExportNameAttribute(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("导出名称不能为空。", nameof(name));
        Name = name;
    }

    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; }

    /// <summary>模板中保存的稳定标识；未填写时使用当前结果对象内的属性路径。</summary>
    public string Id { get; set; } = "";

    /// <summary>导出选项的显示说明；未填写时直接显示 Name。</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>导出选项中显示的单位。</summary>
    public string Unit { get; set; } = "";
}
