using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;

namespace BarChip.Common.Models;

/// <summary>结果集合的稳定身份与属性访问链。</summary>
public sealed record ResultCollectionDefinition(string Id, string SourceId, string DisplayName, Type ElementType,
    IReadOnlyList<PropertyInfo> Access)
{
    public string PropertyPath => string.Join(".", Access.Select(property => property.Name));
    public object? Read(object result) => ResultMetadata.Read(result, Access);

    public void Write(object result, object value)
    {
        var owner = ResultMetadata.Read(result, Access.Take(Access.Count - 1))
            ?? throw new InvalidOperationException($"集合 {PropertyPath} 的父对象为空。");
        Access[^1].SetValue(owner, value);
    }
}

/// <summary>CSV、结果列和数值判定共用的字段定义。</summary>
public sealed record ResultFieldDefinition(string MetricId, string DisplayName, string DefaultHeader, string Unit,
    bool UseInRules, ResultCollectionDefinition? Collection, IReadOnlyList<PropertyInfo> Access)
{
    public string MemberPath => string.Join(".", Access.Select(property => property.Name));
    public string Label => Unit.Length == 0 ? DisplayName : $"{DisplayName} / {Unit}";
    public string Key => Collection is null ? MetricId : $"{Collection.Id}/{MetricId}";
    public Type ValueType => Nullable.GetUnderlyingType(Access[^1].PropertyType) ?? Access[^1].PropertyType;
    public bool IsRuleMetric => UseInRules && ResultMetadata.IsNumber(ValueType);
    public object? Read(object? owner) => ResultMetadata.Read(owner, Access);
}

/// <summary>按类型缓存结果声明。工位配置和实测记录按运行提供。</summary>
public static class ResultMetadata
{
    private sealed record Catalogue(IReadOnlyList<ResultFieldDefinition> Fields,
        IReadOnlyList<ResultCollectionDefinition> Collections,
        IReadOnlyDictionary<(string? CollectionId, string MetricId), ResultFieldDefinition> RuleFields);

    private static readonly ConcurrentDictionary<Type, Catalogue> Cache = new();

    public static IReadOnlyList<ResultFieldDefinition> Fields(Type type) => Cache.GetOrAdd(type, Discover).Fields;
    public static IReadOnlyList<ResultCollectionDefinition> Collections(Type type) => Cache.GetOrAdd(type, Discover).Collections;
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
        var fields = new List<ResultFieldDefinition>();
        var collections = new List<ResultCollectionDefinition>();
        Walk(root, [], null, []);
        var duplicate = fields.GroupBy(field => field.Key).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null) throw new InvalidOperationException($"结果字段标识重复：{duplicate.Key}。");
        return new(fields.AsReadOnly(), collections.AsReadOnly(), fields.Where(field => field.IsRuleMetric)
            .ToDictionary(field => (field.Collection?.Id, field.MetricId)));

        void Walk(Type type, PropertyInfo[] path, ResultCollectionDefinition? parent, HashSet<Type> ancestors)
        {
            if (ancestors.Count >= 12 || !ancestors.Add(type))
                throw new InvalidOperationException($"结果类型 {type.Name} 循环引用或嵌套过深。");

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var field = property.GetCustomAttribute<DataFieldAttribute>();
                var collection = property.GetCustomAttribute<ResultCollectionAttribute>();
                var group = property.IsDefined(typeof(ResultGroupAttribute));
                if (field is null && collection is null && !group) continue;
                if (property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0
                    || (field is null ? 0 : 1) + (collection is null ? 0 : 1) + (group ? 1 : 0) != 1)
                    throw new InvalidOperationException($"结果属性 {type.Name}.{property.Name} 必须公共可读且只有一个结果声明。");

                PropertyInfo[] access = [.. path, property];
                var valueType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (field is not null)
                {
                    ValidateId(field.Id);
                    if (!(IsNumber(valueType) || valueType.IsEnum || valueType == typeof(string) || valueType == typeof(bool)
                          || valueType == typeof(char) || valueType == typeof(DateTime) || valueType == typeof(DateTimeOffset)
                          || valueType == typeof(Guid)))
                        throw new InvalidOperationException($"结果字段 {property.Name} 必须是受支持的标量。");
                    fields.Add(new(field.Id, field.DisplayName, field.DefaultHeader,
                        field.Unit, field.UseInRules, parent, Array.AsReadOnly(access)));
                }
                else if (collection is not null)
                {
                    ValidateId(collection.Id);
                    var sourceId = collection.Source ?? collection.Id;
                    ValidateId(sourceId);
                    if (string.IsNullOrWhiteSpace(collection.DisplayName) ||
                        collection.Id == "scalar" || collections.Any(item => item.Id == collection.Id))
                        throw new InvalidOperationException($"结果集合 {collection.Id} 缺少名称，或标识重复、已保留。");
                    if (parent is not null || !valueType.IsGenericType || valueType.GetGenericTypeDefinition() != typeof(List<>)
                        || property.SetMethod?.IsPublic != true)
                        throw new InvalidOperationException($"集合 {property.Name} 必须是可写的 List<T>，并且不能嵌套其他集合。");
                    var element = valueType.GetGenericArguments()[0];
                    if (!typeof(ResultPointBase).IsAssignableFrom(element) || element.IsAbstract ||
                        element.GetConstructor(Type.EmptyTypes) is null)
                        throw new InvalidOperationException($"集合 {property.Name} 的元素必须继承 ResultPointBase 并提供无参构造。");
                    var definition = new ResultCollectionDefinition(collection.Id, sourceId, collection.DisplayName, element,
                        Array.AsReadOnly(access));
                    collections.Add(definition);
                    var count = fields.Count;
                    Walk(element, [], definition, new(ancestors));
                    if (fields.Count == count) throw new InvalidOperationException($"结果集合 {collection.Id} 没有声明字段。");
                }
                else
                {
                    if (!valueType.IsClass || typeof(IEnumerable).IsAssignableFrom(valueType))
                        throw new InvalidOperationException($"结果组 {property.Name} 必须是对象。");
                    Walk(valueType, access, parent, new(ancestors));
                }
            }
        }
    }

    public static bool IsNumber(Type type) => !type.IsEnum && Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) is
        TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32
        or TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal;

    internal static object? Read(object? value, IEnumerable<PropertyInfo> path)
    {
        foreach (var property in path) value = value is null ? null : property.GetValue(value);
        return value;
    }

    public static void ValidateTarget(GradeMetricTarget target) => _ = ResolveRuleField(target);

    private static ResultFieldDefinition ResolveRuleField(GradeMetricTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.CollectionId is null ? target.PointId is not null : target.PointId is null || target.PointId == Guid.Empty)
            throw new ArgumentException("指标的集合和点身份不一致。", nameof(target));
        return Cache.GetOrAdd(typeof(ResultItem), Discover).RuleFields.GetValueOrDefault((target.CollectionId, target.MetricId))
            ?? throw new InvalidOperationException($"指标已不存在：{Key(target)}。");
    }

    internal static ResultCollectionDefinition Collection<T>(Expression<Func<ResultItem, List<T>>> selector)
        where T : ResultPointBase
    {
        var path = new List<PropertyInfo>();
        Expression? node = selector.Body;
        while (node is MemberExpression { Member: PropertyInfo property } member)
        {
            path.Insert(0, property);
            node = member.Expression;
        }
        if (node != selector.Parameters[0]) throw new ArgumentException("请使用直接的结果集合属性选择器。", nameof(selector));
        return Collections(typeof(ResultItem)).SingleOrDefault(collection => collection.Access.SequenceEqual(path))
            ?? throw new ArgumentException("属性不是已声明的结果集合。", nameof(selector));
    }

    public static bool TryRead(ResultItem result, GradeMetricTarget target, out double value, out string error)
    {
        value = 0;
        error = "";
        ResultFieldDefinition field;
        try { field = ResolveRuleField(target); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            error = ex.Message;
            return false;
        }

        object? owner = result;
        if (field.Collection is { } collection)
        {
            var items = (collection.Read(result) as IEnumerable)?.OfType<ResultPointBase>()
                .Where(point => point.PointId == target.PointId).Take(2).ToArray() ?? [];
            if (items.Length != 1)
            {
                error = items.Length == 0 ? "结果缺少对应配置点。" : "结果包含重复配置点。";
                return false;
            }
            owner = items[0];
        }
        if (field.Read(owner) is not { } raw)
        {
            error = "结果尚无有效数值。";
            return false;
        }
        value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
        if (double.IsFinite(value)) return true;
        error = "结果不是有限数值。";
        return false;
    }
}
