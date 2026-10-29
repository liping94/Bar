using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
namespace BarChip.Common.Models;

/// <summary>结果集合的稳定身份与属性访问链。</summary>
public sealed record GradeCollection(string Id, string SourceId, string DisplayName, Type ElementType, IReadOnlyList<PropertyInfo> Access)
{
    public string PropertyPath => string.Join(".", Access.Select(p => p.Name));
    public object? Read(object result) => GradeMetadata.Read(result, Access);
    public void Write(object result, object value)
    {
        var owner = GradeMetadata.Read(result, Access.Take(Access.Count - 1).ToArray())
            ?? throw new InvalidOperationException($"集合 {PropertyPath} 的父对象为空。");
        Access[^1].SetValue(owner, value);
    }
}

/// <summary>指标身份和展示信息；访问路径不写入规则。</summary>
public sealed record GradeMember(string MetricId, string DisplayName, string Unit, GradeCollection? Collection, IReadOnlyList<PropertyInfo> Access)
{
    public string MemberPath => string.Join(".", Access.Select(p => p.Name));
    public string Label => Unit.Length == 0 ? DisplayName : $"{DisplayName} / {Unit}";
    public string? ExportName => Access[^1].GetCustomAttribute<ExportNameAttribute>()?.Name;
    public string Key => Collection is null ? MetricId : $"{Collection.Id}/{MetricId}";
}

/// <summary>扫描并缓存类型结构，不缓存可变工位实例。</summary>
public static class GradeMetadata
{
    private sealed record Catalogue(IReadOnlyList<GradeMember> Members, IReadOnlyList<GradeCollection> Collections);
    private static readonly ConcurrentDictionary<Type, Catalogue> Cache = new();
    public static IReadOnlyList<GradeMember> Describe(Type type) => Cache.GetOrAdd(type, Discover).Members;
    public static IReadOnlyList<GradeCollection> Collections(Type type) => Cache.GetOrAdd(type, Discover).Collections;
    public static string Key(GradeMetricTarget target) => target.CollectionId is null
        ? $"scalar/{target.MetricId}" : $"{target.CollectionId}/{target.PointId:D}/{target.MetricId}";
    public static string GroupKey(GradeMetricTarget target) => target.CollectionId ?? "scalar";

    public static void ValidateId(string id)
    {
        if (id is null || !Regex.IsMatch(id, "^[a-zA-Z][a-zA-Z0-9_.-]{0,79}$"))
            throw new InvalidOperationException($"无效的测量标识“{id}”。请使用字母开头的字母、数字、点、下划线或连字符。");
    }

    private static Catalogue Discover(Type root)
    {
        var members = new List<GradeMember>(); var collections = new List<GradeCollection>();
        void Walk(Type type, List<PropertyInfo> path, GradeCollection? collection, HashSet<Type> ancestors)
        {
            if (ancestors.Count >= 12 || !ancestors.Add(type)) throw new InvalidOperationException($"指标类型 {type.Name} 循环引用或嵌套过深。");
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetCustomAttribute<GradeAttribute>() is not { } grade) continue;
                ValidateId(grade.Id);
                if (string.IsNullOrWhiteSpace(grade.DisplayName) || property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                    throw new InvalidOperationException($"指标 {type.Name}.{property.Name} 必须公共可读并提供名称。");
                var next = path.Append(property).ToList();
                var valueType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (IsNumber(valueType)) members.Add(new(grade.Id, grade.DisplayName, grade.Unit, collection, next.ToArray()));
                else if (valueType.IsGenericType && valueType.GetGenericTypeDefinition() == typeof(List<>))
                {
                    var element = valueType.GetGenericArguments()[0];
                    if (collection is not null || !typeof(ResultPointBase).IsAssignableFrom(element) || element.IsAbstract
                        || element.GetConstructor(Type.EmptyTypes) is null || property.SetMethod?.IsPublic != true)
                        throw new InvalidOperationException($"集合 {property.Name} 必须是可写 List<T>，元素继承 ResultPointBase 并提供无参构造；不支持集合套集合。");
                    if (grade.Id == "scalar" || collections.Any(c => c.Id == grade.Id)) throw new InvalidOperationException($"集合标识重复或保留：{grade.Id}。");
                    var sourceId = grade.Source ?? grade.Id; ValidateId(sourceId);
                    var definition = new GradeCollection(grade.Id, sourceId, grade.DisplayName, element, next.ToArray());
                    collections.Add(definition); var count = members.Count;
                    Walk(element, [], definition, new(ancestors));
                    if (members.Count == count) throw new InvalidOperationException($"集合 {grade.Id} 没有数值指标。");
                }
                else if (valueType.IsClass && valueType != typeof(string) && !typeof(IEnumerable).IsAssignableFrom(valueType))
                    Walk(valueType, next, collection, new(ancestors));
                else throw new InvalidOperationException($"指标 {property.Name} 的类型 {valueType.Name} 不受支持。");
            }
        }
        Walk(root, [], null, []);
        var duplicate = members.GroupBy(m => m.Key).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null) throw new InvalidOperationException($"指标标识重复：{duplicate.Key}。");
        return new(members.AsReadOnly(), collections.AsReadOnly());
    }

    public static bool IsNumber(Type type) => !type.IsEnum && Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) is
        TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32
        or TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal;

    public static object? Read(object? value, IReadOnlyList<PropertyInfo> path)
    {
        foreach (var property in path) value = value is null ? null : property.GetValue(value);
        return value;
    }
    public static GradeMember Resolve(GradeMetricTarget target) => Describe(typeof(ResultItem))
        .SingleOrDefault(m => m.Collection?.Id == target.CollectionId && m.MetricId == target.MetricId)
        ?? throw new InvalidOperationException($"指标已不存在：{Key(target)}。");
    public static void ValidateTarget(GradeMetricTarget target)
    {
        ArgumentNullException.ThrowIfNull(target); _ = Resolve(target);
        if (target.CollectionId is null ? target.PointId is not null : target.PointId is null || target.PointId == Guid.Empty)
            throw new ArgumentException("指标的集合和点身份不一致。", nameof(target));
    }

    /// <summary>仅解析属性选择器，不执行任意表达式。</summary>
    public static GradeCollection Collection<T>(Expression<Func<ResultItem, List<T>>> selector) where T : ResultPointBase
    {
        var path = new List<PropertyInfo>(); Expression? node = selector.Body;
        while (node is MemberExpression { Member: PropertyInfo property } member) { path.Insert(0, property); node = member.Expression; }
        if (node != selector.Parameters[0]) throw new ArgumentException("请使用直接的结果集合属性选择器。", nameof(selector));
        return Collections(typeof(ResultItem)).SingleOrDefault(c => c.Access.SequenceEqual(path))
            ?? throw new ArgumentException("属性不是已声明的结果集合。", nameof(selector));
    }

    public static bool TryRead(ResultItem result, GradeMetricTarget target, out double value, out string error)
    {
        value = 0; error = ""; GradeMember descriptor;
        try { ValidateTarget(target); descriptor = Resolve(target); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { error = ex.Message; return false; }
        object? owner = result;
        if (descriptor.Collection is { } collection)
        {
            var items = (collection.Read(result) as IEnumerable)?.Cast<object?>()
                .Where(item => item is IGradePoint point && point.PointId == target.PointId).Take(2).ToArray() ?? [];
            if (items.Length != 1) { error = items.Length == 0 ? "结果缺少对应配置点。" : "结果包含重复配置点。"; return false; }
            owner = items[0];
        }
        var raw = Read(owner, descriptor.Access);
        if (raw is null) { error = "结果尚无有效数值。"; return false; }
        value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
        if (!double.IsFinite(value)) { error = "结果不是有限数值。"; return false; }
        return true;
    }
}
