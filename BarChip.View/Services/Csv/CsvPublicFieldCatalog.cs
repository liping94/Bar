using System.Globalization;
using System.Reflection;
using BarChip.Common.Models.Csv;
using FileOperation.Csv;

namespace BarChip.View.Services.Csv;

/// <summary>固定模型的公共字段目录，不再登记全局对象或逐行回调。</summary>
public static class CsvPublicFieldCatalog
{
    public static IReadOnlyList<CsvPublicField> Fields { get; } = CsvFieldMetadata.Fields
        .Select(field => new CsvPublicField(field)).ToArray();

    public static CsvPublicField? Find(string id) => Fields.FirstOrDefault(field => field.Id == id);
}

/// <summary>随当前语言显示公共字段，按稳定标识绑定并按实际路径读取。</summary>
public sealed record CsvPublicField(CsvFieldDescriptor Field)
{
    public PropertyInfo Property => Field.Property;
    public string Id => Field.Id;
    public string Path => Field.Path;
    public string Label => string.IsNullOrWhiteSpace(Field.Metadata.DisplayName)
        ? DefaultHeader : Language.LangService.Instance.GetValue(Field.Metadata.DisplayName);
    public string DefaultHeader => Language.LangService.Instance.GetValue(Field.Metadata.Name);
    public string Unit => Field.Metadata.Unit;
    public bool PerChip => Field.PerChip;
    public CsvValueBinding Binding => new()
    {
        Source = PerChip ? CsvValueSource.Common : CsvValueSource.Document, Path = Path,
        Format = (Nullable.GetUnderlyingType(Property.PropertyType) ?? Property.PropertyType) is var type
            && (type == typeof(DateTime) || type == typeof(DateTimeOffset)) ? "yyyy-MM-dd HH:mm:ss" : ""
    };

    /// <summary>仅供目录展示示例值；真正输出仍读取本次导出的数据快照。</summary>
    public string Preview(object? value)
    {
        var sample = value is null ? null : Property.GetValue(value);
        return sample is DateTimeOffset time ? time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : Convert.ToString(sample, CultureInfo.InvariantCulture) ?? "";
    }
}
