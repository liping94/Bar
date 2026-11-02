using System.Globalization;
using System.Reflection;
using BarChip.Common.Models.Csv;
using FileOperation.Csv;

namespace BarChip.View.Services.Csv;

/// <summary>固定模型的公共字段目录，不再登记全局对象或逐行回调。</summary>
public static class CsvPublicFieldCatalog
{
    public static IReadOnlyList<CsvPublicField> Fields { get; } = CsvFieldMetadata.Fields
        .Select(field => new CsvPublicField(field.Property, field.Metadata,
            field.PerChip ? CsvValueSource.Common : CsvValueSource.Document)).ToArray();

    public static CsvPublicField? Find(string id) => Fields.FirstOrDefault(field => field.Id == id);
}

/// <summary>中文名称随语言切换读取，稳定身份始终为模型属性名。</summary>
public sealed record CsvPublicField(PropertyInfo Property, CsvFieldAttribute Metadata, CsvValueSource Source)
{
    public string Id => Property.Name;
    public string Path => Property.Name;
    public string Label => Language.LangService.Instance.GetValue(Metadata.LabelKey);
    public string Group => Metadata.Group;
    public bool Basic => Metadata.Basic;
    public bool PerChip => Source == CsvValueSource.Common;
    public string SourceLabel => Language.LangService.Instance.GetValue(Group switch
    {
        "chip" => "CsvFieldsChip", "system" => "CsvFieldsSystem", _ => "CsvFieldsFile"
    });
    public CsvValueBinding Binding => new()
    {
        Source = Source, Path = Path,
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
