using System.Reflection;

namespace BarChip.Common.Models.Csv;

/// <summary>公共字段的结构元数据；字段标识统一使用属性名。</summary>
public sealed record CsvFieldDescriptor(PropertyInfo Property, DataFieldAttribute Metadata, bool PerChip)
{
    public string Id => Property.Name;
    public string Path => Property.Name;
}

/// <summary>统一发现公共字段，供 Flow 捕获数据快照、文件路径模板及 View 生成可选目录。</summary>
public static class CsvFieldMetadata
{
    public static IReadOnlyList<CsvFieldDescriptor> Fields { get; } = Discover();

    private static IReadOnlyList<CsvFieldDescriptor> Discover()
    {
        var fields = Describe(typeof(CsvFileInfo), false).Concat(Describe(typeof(CsvChipInfo), true)).ToArray();
        // 文件和 Chip 的模板键共享同一个公共命名空间。
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (!ids.Add(field.Id))
                throw new InvalidOperationException($"CSV 公共字段标识重复：{field.Id}。");
        }
        return Array.AsReadOnly(fields);
    }

    private static IEnumerable<CsvFieldDescriptor> Describe(Type type, bool perChip) => type
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
        .Select(property => (Property: property, Attribute: property.GetCustomAttribute<DataFieldAttribute>()))
        .Where(item => item.Attribute is not null)
        .Select(item => new CsvFieldDescriptor(item.Property, item.Attribute!, perChip));
}
