using System.Collections;
using BarChip.Common.Models.Conditions;

namespace BarChip.Common.Models;

/// <summary>单套逐点测量集合及其工位测点来源的强类型注册项。</summary>
public sealed class MeasurementCollectionRegistration
{
    internal MeasurementCollectionRegistration() { }

    public string Id { get; init; } = "";
    public string SourceId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string ResultPropertyName { get; init; } = "";
    public Type ElementType { get; init; } = typeof(ResultPointBase);
    public Type ListType { get; init; } = typeof(List<ResultPointBase>);
    public bool IsComputed { get; init; }
    /// <summary>工位上对应的配置属性名（用于型号复制依赖检查；计算来源为空）。</summary>
    public string? SourcePropertyName { get; init; }
    /// <summary>用于 CSV 模板展示的条件来源路径（如 SpectralCondition.ConditionItems）。</summary>
    public string ConditionPath { get; init; } = "";

    public Func<ResultItem, IList?> ReadResults { get; init; } = null!;
    public Action<ResultItem, IList> WriteResults { get; init; } = null!;
    public Func<StationTestSettings, IEnumerable<PointConditionBase>?> ReadPoints { get; init; } = null!;
    public Func<StationTestSettings, bool>? HasSourceData { get; init; }
    public Action<StationTestSettings, StationTestSettings>? CopySource { get; init; }
    /// <summary>向观察器登记该来源需要监听的属性对象与集合对象。</summary>
    public Action<StationTestSettings, Action<object?>, Action<object?>>? Observe { get; init; }
}

/// <summary>
/// 集中注册项目中的逐点测量集合与工位测点来源的强类型配对关系，
/// 替代跨类的字符串特性反射配对。新增测量集合时只需在此处添加一条注册项。
/// </summary>
public static class MeasurementRegistry
{
    public static IReadOnlyList<MeasurementCollectionRegistration> Collections { get; } = BuildCollections();

    private static IReadOnlyList<MeasurementCollectionRegistration> BuildCollections()
    {
        MeasurementCollectionRegistration[] entries =
        [
            Create<LivScanResult>(
                id: LivScanResult.SourceId,
                displayName: "LIV",
                resultPropertyName: nameof(ResultItem.LivResults),
                getResults: result => result.LivResults,
                setResults: (result, items) => result.LivResults = items,
                getPoints: station => station.LivConditions.Select((condition, index) => new PointConditionBase
                {
                    PointId = condition.PointId,
                    Name = string.IsNullOrWhiteSpace(condition.Name) ? $"LIV {index + 1}" : condition.Name
                }),
                conditionPath: nameof(StationTestSettings.LivConditions),
                isComputed: true,
                observe: (station, addObj, addCol) =>
                {
                    addCol(station.LivConditions);
                    foreach (var condition in station.LivConditions) addObj(condition);
                }),

            Create<OsaPoint>(
                id: OsaPoint.SourceId,
                displayName: "光谱点",
                resultPropertyName: nameof(ResultItem.OsaPoints),
                getResults: result => result.OsaPoints,
                setResults: (result, items) => result.OsaPoints = items,
                getPoints: station => station.SpectralCondition?.ConditionItems,
                conditionPath: $"{nameof(StationTestSettings.SpectralCondition)}.{nameof(ConditionItem.ConditionItems)}",
                sourcePropertyName: nameof(StationTestSettings.SpectralCondition),
                hasSourceData: station => station.SpectralCondition is not null,
                copySource: (from, to) => to.SpectralCondition = from.SpectralCondition,
                observe: (station, addObj, addCol) =>
                {
                    if (station.SpectralCondition is not { } spec) return;
                    addObj(spec);
                    addCol(spec.ConditionItems);
                    foreach (var point in spec.ConditionItems) addObj(point);
                }),

            Create<WavelengthDifferenceResult>(
                id: WavelengthDifferenceRule.SourceId,
                displayName: "波长差规则",
                resultPropertyName: nameof(ResultItem.WavelengthDifferences),
                getResults: result => result.WavelengthDifferences,
                setResults: (result, items) => result.WavelengthDifferences = items,
                getPoints: station => station.SpectralCondition?.WavelengthDifferenceRules,
                conditionPath: $"{nameof(StationTestSettings.SpectralCondition)}.{nameof(SpectralCondition.WavelengthDifferenceRules)}",
                sourcePropertyName: nameof(StationTestSettings.SpectralCondition),
                hasSourceData: station => station.SpectralCondition is not null,
                copySource: (from, to) => to.SpectralCondition = from.SpectralCondition,
                observe: (station, addObj, addCol) =>
                {
                    if (station.SpectralCondition is not { } spec) return;
                    addObj(spec);
                    addCol(spec.WavelengthDifferenceRules);
                    foreach (var rule in spec.WavelengthDifferenceRules) addObj(rule);
                }),

            Create<VfPoint>(
                id: VfPoint.SourceId,
                displayName: "Vf电压",
                resultPropertyName: nameof(ResultItem.VfPoints),
                getResults: result => result.VfPoints,
                setResults: (result, items) => result.VfPoints = items,
                getPoints: station => station.LivConditions
                    .SelectMany(condition => condition.Metering.Find(DataType.Vf)?.ConditionItems ?? []),
                conditionPath: $"{nameof(StationTestSettings.LivConditions)}.{nameof(LivCondition.Metering)}[{DataType.Vf}]",
                isComputed: true,
                observe: (station, addObj, addCol) =>
                {
                    addCol(station.LivConditions);
                    foreach (var condition in station.LivConditions)
                    {
                        addObj(condition);
                        addObj(condition.Metering);
                        addCol(condition.Metering.Items);
                        if (condition.Metering.Find(DataType.Vf) is not { } vf) continue;
                        addObj(vf);
                        addCol(vf.ConditionItems);
                        foreach (var point in vf.ConditionItems) addObj(point);
                    }
                })
        ];

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var properties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Id) || entry.Id == "scalar" || !ids.Add(entry.Id))
                throw new InvalidOperationException($"结果集合标识无效或重复：{entry.Id}。");
            if (string.IsNullOrWhiteSpace(entry.ResultPropertyName) || !properties.Add(entry.ResultPropertyName))
                throw new InvalidOperationException($"结果集合属性无效或重复：{entry.ResultPropertyName}。");
        }
        return Array.AsReadOnly(entries);
    }

    private static MeasurementCollectionRegistration Create<TPoint>(
        string id,
        string displayName,
        string resultPropertyName,
        Func<ResultItem, List<TPoint>> getResults,
        Action<ResultItem, List<TPoint>> setResults,
        Func<StationTestSettings, IEnumerable<PointConditionBase>?> getPoints,
        string conditionPath,
        string? sourcePropertyName = null,
        bool isComputed = false,
        Func<StationTestSettings, bool>? hasSourceData = null,
        Action<StationTestSettings, StationTestSettings>? copySource = null,
        Action<StationTestSettings, Action<object?>, Action<object?>>? observe = null,
        string? sourceId = null)
        where TPoint : ResultPointBase, new()
    {
        return new MeasurementCollectionRegistration
        {
            Id = id,
            SourceId = sourceId ?? id,
            DisplayName = displayName,
            ResultPropertyName = resultPropertyName,
            ElementType = typeof(TPoint),
            ListType = typeof(List<TPoint>),
            IsComputed = isComputed,
            SourcePropertyName = sourcePropertyName,
            ConditionPath = conditionPath,
            ReadResults = getResults,
            WriteResults = (result, items) => setResults(result, items as List<TPoint> ?? items.Cast<TPoint>().ToList()),
            ReadPoints = getPoints,
            HasSourceData = hasSourceData,
            CopySource = copySource,
            Observe = observe
        };
    }
}
