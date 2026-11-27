using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;

namespace BarChip.Common.Models;

/// <summary>可导出的结果字段；字符串、日期等字段不需要声明为数值判定指标。</summary>
public sealed record ResultExportMember(string MetricId, string DisplayName, string DefaultHeader, string Unit,
    GradeCollection? Collection, IReadOnlyList<PropertyInfo> Access)
{
    public string Key => Collection is null ? MetricId : $"{Collection.Id}/{MetricId}";
    public string MemberPath => string.Join(".", Access.Select(property => property.Name));
    public Type ValueType => Nullable.GetUnderlyingType(Access[^1].PropertyType) ?? Access[^1].PropertyType;
}

/// <summary>按 CsvTemplateField 发现导出字段，复用测量集合身份，不改变合格和分档的数值目录。</summary>
public static class ResultExportMetadata
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<ResultExportMember>> Cache = new();

    public static IReadOnlyList<ResultExportMember> Describe(Type type) => Cache.GetOrAdd(type, Discover);

    private static IReadOnlyList<ResultExportMember> Discover(Type root)
    {
        var collections = GradeMetadata.Collections(root);
        var members = new List<ResultExportMember>();

        void Walk(Type type, List<PropertyInfo> path, GradeCollection? collection, HashSet<Type> ancestors)
        {
            if (ancestors.Count >= 12 || !ancestors.Add(type))
                throw new InvalidOperationException($"导出类型 {type.Name} 循环引用或嵌套过深。");

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var grade = property.GetCustomAttribute<GradeAttribute>();
                var export = property.GetCustomAttribute<CsvTemplateFieldAttribute>();
                if (grade is null && export is null) continue;
                if (property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                    throw new InvalidOperationException($"导出字段 {type.Name}.{property.Name} 必须公共可读且不能是索引器。");

                var next = path.Append(property).ToList();
                if (export is not null)
                {
                    // 导出身份与展示信息全部读取 CsvTemplateField；集合信息仅用于定位测量点结果。
                    var id = string.IsNullOrWhiteSpace(export.Id)
                        ? string.Join(".", next.Select(member => member.Name)) : export.Id;
                    GradeMetadata.ValidateId(id);
                    var displayName = string.IsNullOrWhiteSpace(export.DisplayName) ? export.Name : export.DisplayName;
                    members.Add(new(id, displayName, export.Name, export.Unit, collection, next.ToArray()));
                }

                // 沿用已声明的嵌套结果结构；点集合由下方按集合身份单独扫描。
                var valueType = property.PropertyType;
                if (grade is not null && valueType.IsClass && valueType != typeof(string)
                    && !typeof(IEnumerable).IsAssignableFrom(valueType))
                    Walk(valueType, next, collection, new(ancestors));
            }
        }

        Walk(root, [], null, []);
        foreach (var collection in collections)
            Walk(collection.ElementType, [], collection, []);

        var duplicate = members.GroupBy(member => member.Key).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null) throw new InvalidOperationException($"导出字段标识重复：{duplicate.Key}。");
        return members.AsReadOnly();
    }
}
