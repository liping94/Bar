using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace BarChip.Common.Models;

/// <summary>结果集合的稳定身份与强类型读写委托。</summary>
public sealed record ResultCollectionDefinition(MeasurementCollectionRegistration Registration)
{
    public string Id => Registration.Id;
    public string SourceId => Registration.SourceId;
    public string DisplayName => Registration.DisplayName;
    public Type ElementType => Registration.ElementType;
    public Type ListType => Registration.ListType;
    public string PropertyPath => Registration.ResultPropertyName;

    public IList? Read(ResultItem result) => Registration.ReadResults(result);

    public void Write(ResultItem result, IList value) => Registration.WriteResults(result, value);
}

/// <summary>CSV、结果列和数值判定共用的字段定义；字段标识统一为属性名。</summary>
public sealed record ResultFieldDefinition(string MetricId, string DisplayName, string DefaultHeader, string Unit,
    bool UseInRules, ResultCollectionDefinition? Collection, PropertyInfo Property)
{
    public string MemberPath => Property.Name;
    public string Label => Unit.Length == 0 ? DisplayName : $"{DisplayName} / {Unit}";
    public string Key => Collection is null ? MetricId : $"{Collection.Id}/{MetricId}";
    public Type ValueType => Nullable.GetUnderlyingType(Property.PropertyType) ?? Property.PropertyType;
    public bool IsRuleMetric => UseInRules && ResultMetadata.IsNumber(ValueType);
    public object? Read(object? owner) => owner is null ? null : Property.GetValue(owner);
}

/// <summary>集中管理 ResultItem 标量字段与 MeasurementRegistry 集合字段的元数据目录。</summary>
public static class ResultMetadata
{
    private sealed record Catalogue(IReadOnlyList<ResultFieldDefinition> Fields,
        IReadOnlyList<ResultCollectionDefinition> Collections,
        IReadOnlyDictionary<(string? CollectionId, string MetricId), ResultFieldDefinition> RuleFields);

    private static readonly Catalogue Current = Discover();

    public static IReadOnlyList<ResultFieldDefinition> AllFields => Current.Fields;
    public static IReadOnlyList<ResultCollectionDefinition> AllCollections => Current.Collections;

    public static IReadOnlyList<ResultFieldDefinition> Fields(Type type) => type == typeof(ResultItem)
        ? Current.Fields : throw new NotSupportedException($"仅支持扫描 {nameof(ResultItem)} 结果类型。");

    public static IReadOnlyList<ResultCollectionDefinition> Collections(Type type) => type == typeof(ResultItem)
        ? Current.Collections : throw new NotSupportedException($"仅支持读取 {nameof(ResultItem)} 集合。");

    public static string Key(GradeMetricTarget target) => target.CollectionId is null
        ? $"scalar/{target.MetricId}" : $"{target.CollectionId}/{target.PointId:D}/{target.MetricId}";
    public static string GroupKey(GradeMetricTarget target) => target.CollectionId ?? "scalar";

    private static Catalogue Discover()
    {
        var fields = new List<ResultFieldDefinition>();
        var collections = MeasurementRegistry.Collections
            .Select(registration => new ResultCollectionDefinition(registration))
            .ToArray();

        ScanFields(typeof(ResultItem), null);
        foreach (var collection in collections)
        {
            var before = fields.Count;
            ScanFields(collection.ElementType, collection);
            if (fields.Count == before)
                throw new InvalidOperationException($"结果集合 {collection.Id} 没有声明任何 [DataField] 字段。");
        }

        var duplicate = fields.GroupBy(field => field.Key, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null) throw new InvalidOperationException($"结果字段标识重复：{duplicate.Key}。");

        return new(Array.AsReadOnly(fields.ToArray()), Array.AsReadOnly(collections),
            fields.Where(field => field.IsRuleMetric).ToDictionary(field => (field.Collection?.Id, field.MetricId)));

        void ScanFields(Type type, ResultCollectionDefinition? collection)
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var field = property.GetCustomAttribute<DataFieldAttribute>();
                if (field is null) continue;
                if (property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                    throw new InvalidOperationException($"结果属性 {type.Name}.{property.Name} 必须是公共可读属性。");
                var valueType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (!IsSupportedScalar(valueType))
                    throw new InvalidOperationException($"结果字段 {type.Name}.{property.Name} 必须是受支持的标量。");

                fields.Add(new(property.Name, field.DisplayName, field.DefaultHeader,
                    field.Unit, field.UseInRules, collection, property));
            }
        }
    }

    private static bool IsSupportedScalar(Type valueType) => IsNumber(valueType) || valueType.IsEnum
        || valueType == typeof(string) || valueType == typeof(bool) || valueType == typeof(char)
        || valueType == typeof(DateTime) || valueType == typeof(DateTimeOffset) || valueType == typeof(Guid);

    public static bool IsNumber(Type type) => !type.IsEnum && Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) is
        TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32
        or TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal;

    public static void ValidateTarget(GradeMetricTarget target) => _ = ResolveRuleField(target);

    internal static ResultFieldDefinition ResolveRuleField(GradeMetricTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.CollectionId is null ? target.PointId is not null : target.PointId is null || target.PointId == Guid.Empty)
            throw new ArgumentException("指标的集合和点身份不一致。", nameof(target));
        return Current.RuleFields.GetValueOrDefault((target.CollectionId, target.MetricId))
            ?? throw new InvalidOperationException($"指标已不存在：{Key(target)}。");
    }

    internal static ResultCollectionDefinition Collection<T>(Expression<Func<ResultItem, List<T>>> selector)
        where T : ResultPointBase
    {
        if (selector.Body is not MemberExpression { Member: PropertyInfo property, Expression: var owner }
            || owner != selector.Parameters[0])
            throw new ArgumentException("请使用直接的结果集合属性选择器。", nameof(selector));

        return Current.Collections.SingleOrDefault(collection => collection.PropertyPath == property.Name)
            ?? throw new ArgumentException("属性不是已注册的结果集合。", nameof(selector));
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
            var items = collection.Read(result)?.OfType<ResultPointBase>()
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
