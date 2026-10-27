namespace BarChip.Common.Models;

/// <summary>
/// 指定测试结果属性在导出表头中使用的名称。只影响表头，不改变取值路径或持久化属性名。 未标注此特性的结果属性不会作为模板的可选输出指标。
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
}
