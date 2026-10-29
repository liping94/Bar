using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace BarChip.Common.Models;

/// <summary>工位配置中的一个来源声明。</summary>
public sealed record PointSourceDefinition(string Id, PropertyInfo Property, PropertyInfo? ItemsProperty, Type ElementType)
{
    public string DisplayName => string.Join(" / ", GradeMetadata.Collections(typeof(ResultItem)).Where(c => c.SourceId == Id).Select(c => c.DisplayName));
    public object? Owner(object station) => ItemsProperty is null ? station : Property.GetValue(station);
    public IList? Items(object station) => (ItemsProperty is null ? Property.GetValue(station)
        : Property.GetValue(station) is { } owner ? ItemsProperty.GetValue(owner) : null) as IList;


}

/// <summary>扫描明确标记的配置属性，不访问设备或任意对象图。</summary>
public static class PointSourceCatalogue
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<PointSourceDefinition>> Cache = new();
    public static IReadOnlyList<PointSourceDefinition> Describe(Type type) => Cache.GetOrAdd(type, Discover);

    private static IReadOnlyList<PointSourceDefinition> Discover(Type type)
    {
        var sources = new List<PointSourceDefinition>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetCustomAttribute<PointSourceAttribute>() is not { } attribute) continue;
            GradeMetadata.ValidateId(attribute.Id);
            if (property.GetMethod?.IsPublic != true || property.SetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                throw new InvalidOperationException($"配置来源 {property.Name} 必须是公共可读写属性。");
            var itemsProperty = attribute.ItemsProperty is null ? null : property.PropertyType.GetProperty(attribute.ItemsProperty)
                ?? throw new InvalidOperationException($"来源 {attribute.Id} 找不到集合属性 {attribute.ItemsProperty}。");
            var itemsType = itemsProperty?.PropertyType ?? property.PropertyType;
            var element = itemsType.GetInterfaces().Append(itemsType)
                .FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
            if (!typeof(IList).IsAssignableFrom(itemsType) || element is null || !typeof(PointConditionBase).IsAssignableFrom(element))
                throw new InvalidOperationException($"来源 {attribute.Id} 必须是实现 IList 的配置点集合，元素继承 PointConditionBase。");
            if (!typeof(System.Collections.Specialized.INotifyCollectionChanged).IsAssignableFrom(itemsType))
                throw new InvalidOperationException($"来源 {attribute.Id} 必须使用支持变更通知的集合，例如 ObservableCollection<T>。");
            if (itemsProperty is not null && (itemsProperty.GetMethod?.IsPublic != true || itemsProperty.SetMethod?.IsPublic != true
                || !typeof(System.ComponentModel.INotifyPropertyChanged).IsAssignableFrom(property.PropertyType)))
                throw new InvalidOperationException($"来源 {attribute.Id} 的配置容器必须通知属性变化，内部集合必须可读写。");
            if (!typeof(System.ComponentModel.INotifyPropertyChanged).IsAssignableFrom(type))
                throw new InvalidOperationException("工位配置必须通知来源属性替换。");
            if (sources.Any(s => s.Id == attribute.Id)) throw new InvalidOperationException($"配置来源标识重复：{attribute.Id}。");
            sources.Add(new(attribute.Id, property, itemsProperty, element));
        }
        foreach (var collection in GradeMetadata.Collections(typeof(ResultItem)))
            if (!sources.Any(s => s.Id == collection.SourceId))
                throw new InvalidOperationException($"结果集合 {collection.Id} 缺少 PointSource(\"{collection.SourceId}\") 配置来源。");
        return sources.AsReadOnly();
    }

    /// <summary>读取并验证当前配置。空集合有效，空点或重复身份无效。</summary>
    public static IReadOnlyList<PointConditionBase> Points(object station, PointSourceDefinition source)
    {
        if (source.Owner(station) is null) return Array.Empty<PointConditionBase>();
        var items = source.Items(station);
        if (items is null) return Array.Empty<PointConditionBase>();
        var result = new List<PointConditionBase>(); var ids = new HashSet<Guid>();
        foreach (var item in items)
        {
            if (item is not PointConditionBase point || point.PointId == Guid.Empty || !ids.Add(point.PointId))
                throw new InvalidOperationException($"来源 {source.Id} 包含空点、空身份或重复身份。");
            Validator.ValidateObject(point, new(point), true);
            foreach (var property in point.GetType().GetProperties().Where(p => p.GetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 && GradeMetadata.IsNumber(p.PropertyType)))
                if (property.GetValue(point) is { } value && !double.IsFinite(Convert.ToDouble(value)))
                    throw new InvalidOperationException($"来源 {source.Id} 的 {property.Name} 必须是有限数值。");
            result.Add(point);
        }
        return result.AsReadOnly();
    }

    public static void Validate(object station)
    {
        foreach (var source in Describe(station.GetType())) _ = Points(station, source);
    }

    /// <summary>在运行开始时冻结来源和全部配置属性。</summary>
    public static PointPlan Capture(object station) => new(Describe(station.GetType()).Select(source =>
        new PointPlanSource(source.Id, source.DisplayName,
            Points(station, source).Select((point, index) => new MeasurementPoint(source.Id, index, point)).ToArray())));
}

/// <summary>运行点句柄；外部只能取得配置副本，不能修改计划。</summary>
public sealed class MeasurementPoint
{
    private readonly PointConditionBase _condition;
    internal MeasurementPoint(string sourceId, int position, PointConditionBase point)
    {
        SourceId = sourceId; Position = position; _condition = DataSnapshot.Copy(point);
        PointId = point.PointId; Name = string.IsNullOrWhiteSpace(point.Name) ? $"点 {position + 1}" : point.Name;
    }
    public string SourceId { get; }
    public Guid PointId { get; }
    public int Position { get; }
    public string Name { get; }
    public T Configuration<T>() where T : PointConditionBase => _condition is T typed
        ? DataSnapshot.Copy(typed) : throw new InvalidOperationException($"配置点类型为 {_condition.GetType().Name}，不能读取为 {typeof(T).Name}。");
}

/// <summary>来源内的只读运行点集合。</summary>
public sealed class PointPlanSource
{
    internal PointPlanSource(string id, string displayName, MeasurementPoint[] points)
    { Id = id; DisplayName = displayName; Points = Array.AsReadOnly(points); }
    public string Id { get; }
    public string DisplayName { get; }
    public IReadOnlyList<MeasurementPoint> Points { get; }
}

/// <summary>每次运行独立持有的全部点计划。</summary>
public sealed class PointPlan
{
    internal PointPlan(IEnumerable<PointPlanSource> sources) => Sources = Array.AsReadOnly(sources.ToArray());
    public IReadOnlyList<PointPlanSource> Sources { get; }
    public IReadOnlyList<MeasurementPoint> Points(string sourceId) => Sources.SingleOrDefault(s => s.Id == sourceId)?.Points
        ?? throw new InvalidOperationException($"本次运行没有配置来源 {sourceId}。");
    public bool Contains(MeasurementPoint point) => Sources.Any(s => s.Id == point.SourceId && s.Points.Any(p => ReferenceEquals(p, point)));
}
