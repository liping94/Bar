using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using BarChip.Common.Models.Conditions;
using Validator = System.ComponentModel.DataAnnotations.Validator;

namespace BarChip.Common.Models;

/// <summary>工位配置中的一个来源声明。</summary>
public sealed record PointSourceDefinition(string Id, PropertyInfo Property, PropertyInfo? ItemsProperty, Type ElementType,
    DataType? MeteringType = null, bool IsComputed = false)
{
    public string DisplayName => string.Join(" / ", ResultMetadata.Collections(typeof(ResultItem)).Where(c => c.SourceId == Id).Select(c => c.DisplayName));
    public object? Owner(object station)
    {
        if (ItemsProperty is null) return station;
        var owner = Property.GetValue(station);
        return MeteringType is { } type ? ((Condition?)owner)?.Find(type) : owner;
    }

    public IList? Items(object station) => (ItemsProperty is null ? Property.GetValue(station)
        : Owner(station) is { } owner ? ItemsProperty.GetValue(owner) : null) as IList;

    /// <summary>从已深拷贝的工位复制此来源。计量来源只复制对应类别。</summary>
    public void CopyTo(object detachedStation, object targetStation)
    {
        if (IsComputed) return;
        if (MeteringType is not { } type)
        {
            Property.SetValue(targetStation, Property.GetValue(detachedStation));
            return;
        }
        if (Owner(detachedStation) is not ConditionItem group) return;
        var metering = (Condition?)Property.GetValue(targetStation) ?? new Condition();
        var existing = metering.Find(type);
        if (ReferenceEquals(group, existing)) return;

        var groups = metering.Items ??= [];
        if (existing is null)
            groups.Add(group);
        else
            groups[groups.IndexOf(existing)] = group;
        Property.SetValue(targetStation, metering);
    }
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
            // 同一个计量配置属性可按类别登记多个来源，各自只读取对应类别的点。
            foreach (var attribute in property.GetCustomAttributes<PointSourceAttribute>())
            {
                ResultMetadata.ValidateId(attribute.Id);
                if (property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                    throw new InvalidOperationException($"配置来源 {property.Name} 必须是公共可读属性。");
                if (!attribute.IsComputed && property.SetMethod?.IsPublic != true)
                    throw new InvalidOperationException($"配置来源 {property.Name} 必须是公共可读写属性。");
                if (attribute.IsComputed && (attribute.ItemsProperty is not null || property.SetMethod?.IsPublic == true))
                    throw new InvalidOperationException($"计算来源 {property.Name} 必须直接声明为只读集合。");
                if (attribute.MeteringType is not null && property.PropertyType != typeof(Condition))
                    throw new InvalidOperationException($"来源 {attribute.Id} 的计量类别必须声明在 Condition 属性上。");
                var ownerType = attribute.MeteringType is null ? property.PropertyType : typeof(ConditionItem);
                var itemsProperty = attribute.ItemsProperty is null ? null : ownerType.GetProperty(attribute.ItemsProperty)
                    ?? throw new InvalidOperationException($"来源 {attribute.Id} 找不到集合属性 {attribute.ItemsProperty}。");
                var itemsType = itemsProperty?.PropertyType ?? property.PropertyType;
                var element = itemsType.GetInterfaces().Append(itemsType)
                    .FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
                if (!typeof(IList).IsAssignableFrom(itemsType) || element is null || !typeof(PointConditionBase).IsAssignableFrom(element))
                    throw new InvalidOperationException($"来源 {attribute.Id} 必须是实现 IList 的配置点集合，元素继承 PointConditionBase。");
                if (!attribute.IsComputed && !typeof(System.Collections.Specialized.INotifyCollectionChanged).IsAssignableFrom(itemsType))
                    throw new InvalidOperationException($"来源 {attribute.Id} 必须使用支持变更通知的集合，例如 ObservableCollection<T>。");
                if (itemsProperty is not null && (itemsProperty.GetMethod?.IsPublic != true || itemsProperty.SetMethod?.IsPublic != true
                    || !typeof(System.ComponentModel.INotifyPropertyChanged).IsAssignableFrom(ownerType)))
                    throw new InvalidOperationException($"来源 {attribute.Id} 的配置容器必须通知属性变化，内部集合必须可读写。");
                if (!typeof(System.ComponentModel.INotifyPropertyChanged).IsAssignableFrom(type))
                    throw new InvalidOperationException("工位配置必须通知来源属性替换。");
                if (sources.Any(s => s.Id == attribute.Id)) throw new InvalidOperationException($"配置来源标识重复：{attribute.Id}。");
                sources.Add(new(attribute.Id, property, itemsProperty, element, attribute.MeteringType, attribute.IsComputed));
            }
        }
        foreach (var collection in ResultMetadata.Collections(typeof(ResultItem)))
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
            foreach (var property in point.GetType().GetProperties().Where(p => p.GetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 && ResultMetadata.IsNumber(p.PropertyType)))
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

    /// <summary>按配置索引生成运行顺序，并在运行开始时冻结来源和全部配置属性。</summary>
    public static PointPlan Capture(object station) => new(Describe(station.GetType()).Select(source =>
    {
        var points = Points(station, source);
        // 计量点的 Index 才是配置的测试顺序，集合可能因加载或编辑而尚未按它排列。
        // 同索引保持原集合顺序；没有索引约定的来源继续使用集合顺序，不修改原配置。
        IEnumerable<PointConditionBase> ordered = points.All(point => point is ConditionBaseItem)
            ? points.Cast<ConditionBaseItem>().OrderBy(point => point.Index)
            : points;
        return new PointPlanSource(source.Id, source.DisplayName,
            ordered.Select((point, position) => new MeasurementPoint(source.Id, position, point)).ToArray());
    }));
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
    /// <summary>排序后的连续执行位置，从零开始；原配置索引从 Configuration 中读取。</summary>
    public int Position { get; }
    public string Name { get; }
    /// <summary>读取当前点的完整条件快照，保留实际配置类型、Index 和全部设定值。</summary>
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
