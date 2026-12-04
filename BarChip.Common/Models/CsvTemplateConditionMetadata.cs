using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Newtonsoft.Json;

namespace BarChip.Common.Models;

/// <summary>条件字段的模板键和实际属性路径。描述符不持有工位或测点实例。</summary>
public sealed record CsvTemplateConditionMember(string Key, string Name, string DisplayName, string Unit,
    IReadOnlyList<PropertyInfo> Access)
{
    public string Path => string.Join(".", Access.Select(property => property.Name));
    public Type ValueType => Nullable.GetUnderlyingType(Access[^1].PropertyType) ?? Access[^1].PropertyType;

    /// <summary>父对象不存在时不列出字段，属性本身为空时保留字段并输出空值。</summary>
    public bool TryRead(object root, out object? value)
    {
        object? owner = root;
        for (var i = 0; i < Access.Count - 1 && owner is not null; i++)
            owner = Access[i].GetValue(owner);
        value = owner is null ? null : Access[^1].GetValue(owner);
        return owner is not null;
    }
}

/// <summary>扫描共享配置与实际测点类型，只缓存属性结构。</summary>
public static class CsvTemplateConditionMetadata
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<CsvTemplateConditionMember>> Cache = new();

    public static IReadOnlyList<CsvTemplateConditionMember> StationFields => Describe(typeof(StationTestSettings));

    public static IReadOnlyList<CsvTemplateConditionMember> ConditionFields(Type conditionType) => Describe(conditionType);
    public static IReadOnlyList<CsvTemplateConditionMember> PointFields(Type pointType) => Describe(pointType);

    /// <summary>读取形如 LivConditions[2] 的定位，序号与条件页签一致。</summary>
    public static string? ConditionCollection(string locator)
    {
        var bracket = locator.IndexOf('[');
        if (bracket < 0 || locator[^1] != ']'
            || !int.TryParse(locator.AsSpan(bracket + 1, locator.Length - bracket - 2),
                NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index < 1)
            return null;
        var collection = locator[..bracket];
        return collection is nameof(StationTestSettings.LivConditions) or nameof(StationTestSettings.EaConditions)
            or nameof(StationTestSettings.SoaConditions) ? collection : null;
    }

    private static IReadOnlyList<CsvTemplateConditionMember> Describe(Type type) => Cache.GetOrAdd(type, Discover);

    private static IReadOnlyList<CsvTemplateConditionMember> Discover(Type root)
    {
        var fields = new List<CsvTemplateConditionMember>();

        void Walk(Type type, PropertyInfo[] path, HashSet<Type> ancestors)
        {
            if (!ancestors.Add(type)) return;

            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                var field = property.GetCustomAttribute<DataFieldAttribute>();
                var valueType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                {
                    if (field is not null)
                        throw new InvalidOperationException($"CSV 条件字段 {type.Name}.{property.Name} 必须是公共可读属性。");
                    continue;
                }

                PropertyInfo[] access = [.. path, property];
                if (field is not null)
                {
                    if (!IsScalar(valueType))
                        throw new InvalidOperationException($"CSV 条件字段 {type.Name}.{property.Name} 必须是标量。");
                    ResultMetadata.ValidateId(field.Id);
                    // 父路径定位配置组，字段的显式 ID 标识末段。
                    var key = string.Join(".", path.Select(parent => parent.Name).Append(field.Id));
                    fields.Add(new(key, field.DefaultHeader, field.DisplayName, field.Unit, Array.AsReadOnly(access)));
                }
                else if (CanDescend(valueType, root) && !property.IsDefined(typeof(JsonIgnoreAttribute)))
                {
                    Walk(valueType, access, ancestors);
                }
            }

            ancestors.Remove(type);
        }

        Walk(root, [], []);
        var duplicate = fields.GroupBy(field => field.Key, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException($"CSV 条件字段标识重复：{duplicate.Key}。");
        return fields.AsReadOnly();
    }

    private static bool IsScalar(Type type) => ResultMetadata.IsNumber(type) || type.IsEnum
        || type == typeof(string) || type == typeof(char) || type == typeof(bool) || type == typeof(Guid)
        || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan);

    // 集合身份由 PointSourceCatalogue 管理，工位标量扫描不遍历集合或宿主对象。
    private static bool CanDescend(Type type, Type root) => type.IsClass && type != typeof(string)
        && !typeof(IEnumerable).IsAssignableFrom(type) && !typeof(PointConditionBase).IsAssignableFrom(type)
        && (type.Assembly == root.Assembly || type.Assembly == typeof(StationTestSettings).Assembly);
}
