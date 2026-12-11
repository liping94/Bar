using BarChip.Common.Models.Conditions;
using Validator = System.ComponentModel.DataAnnotations.Validator;

namespace BarChip.Common.Models;

/// <summary>由集中注册表派生的工位测点来源定义。</summary>
public sealed class PointSourceDefinition
{
    private readonly MeasurementCollectionRegistration _registration;

    internal PointSourceDefinition(MeasurementCollectionRegistration registration) => _registration = registration;

    public string Id => _registration.SourceId;
    public string DisplayName => _registration.DisplayName;
    public bool IsComputed => _registration.IsComputed;
    public string? SourcePropertyName => _registration.SourcePropertyName;
    public string ConditionPath => _registration.ConditionPath;

    public IEnumerable<PointConditionBase>? ReadPoints(StationTestSettings station)
        => _registration.ReadPoints(station);

    public bool HasSource(StationTestSettings station)
        => _registration.HasSourceData?.Invoke(station) ?? false;

    public void CopyTo(StationTestSettings from, StationTestSettings to)
        => _registration.CopySource?.Invoke(from, to);

    public void Observe(StationTestSettings station, Action<object?> addObject, Action<object?> addCollection)
        => _registration.Observe?.Invoke(station, addObject, addCollection);
}

/// <summary>基于 MeasurementRegistry 提供测点来源目录，并负责校验与冻结运行点计划。</summary>
public static class PointSourceCatalogue
{
    public static IReadOnlyList<PointSourceDefinition> Sources { get; } = MeasurementRegistry.Collections
        .GroupBy(collection => collection.SourceId, StringComparer.Ordinal)
        .Select(group => new PointSourceDefinition(group.First()))
        .ToArray();

    public static IReadOnlyList<PointSourceDefinition> Describe(Type _) => Sources;

    /// <summary>读取并验证当前配置。空集合有效，空点或重复身份无效。</summary>
    public static IReadOnlyList<PointConditionBase> Points(StationTestSettings station, PointSourceDefinition source)
    {
        var items = source.ReadPoints(station);
        if (items is null) return Array.Empty<PointConditionBase>();
        var result = new List<PointConditionBase>();
        var ids = new HashSet<Guid>();
        foreach (var point in items)
        {
            if (point is null || point.PointId == Guid.Empty || !ids.Add(point.PointId))
                throw new InvalidOperationException($"来源 {source.Id} 包含空点、空身份或重复身份。");
            Validator.ValidateObject(point, new(point), true);
            foreach (var property in point.GetType().GetProperties().Where(p => p.GetMethod?.IsPublic == true
                && p.GetIndexParameters().Length == 0 && ResultMetadata.IsNumber(p.PropertyType)))
            {
                if (property.GetValue(point) is { } value && !double.IsFinite(Convert.ToDouble(value)))
                    throw new InvalidOperationException($"来源 {source.Id} 的 {property.Name} 必须是有限数值。");
            }
            result.Add(point);
        }
        return result.AsReadOnly();
    }

    public static void Validate(StationTestSettings station)
    {
        foreach (var source in Sources) _ = Points(station, source);
    }

    /// <summary>按配置索引生成运行顺序，并在运行开始时冻结来源和全部配置属性。</summary>
    public static PointPlan Capture(StationTestSettings station) => new(Sources.Select(source =>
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
