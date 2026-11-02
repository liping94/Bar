using System.Reflection;

namespace BarChip.Common.Models.Csv;

/// <summary>公共字段的结构元数据，不包含界面资源或 CSV 写入器类型。</summary>
public sealed record CsvFieldDescriptor(PropertyInfo Property, CsvFieldAttribute Metadata, bool PerChip)
{
    public string Id => Property.Name;
}

/// <summary>统一发现公共字段，供 Flow 捕获数据快照及 View 生成可选目录。</summary>
public static class CsvFieldMetadata
{
    public static IReadOnlyList<CsvFieldDescriptor> Fields { get; } = Array.AsReadOnly(
        Describe(typeof(CsvFileInfo), false).Concat(Describe(typeof(CsvChipInfo), true)).ToArray());

    private static IEnumerable<CsvFieldDescriptor> Describe(Type type, bool perChip) => type
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
        .Select(property => (Property: property, Attribute: property.GetCustomAttribute<CsvFieldAttribute>()))
        .Where(item => item.Attribute is not null)
        .Select(item => new CsvFieldDescriptor(item.Property, item.Attribute!, perChip));
}
