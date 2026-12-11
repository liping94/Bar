using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;

namespace BarChip.View.Services.Evaluation;

public sealed record MeasurementGroup(string Id, string Name);

/// <summary>分档、合格条件和导出共用的工位指标目录。</summary>
public static class StationMeasurementCatalogue
{
    public static IReadOnlyList<MeasurementGroup> Groups() =>
        new[] { new MeasurementGroup("scalar", Language.LangService.Instance.GetValue("UiScalarProperties")) }
            .Concat(ResultMetadata.AllCollections.Select(c => new MeasurementGroup(c.Id, c.DisplayName))).ToArray();

    internal static IReadOnlyDictionary<Guid, string> VfConditionTitles(StationCondition station) => station.LivConditions
        .SelectMany((condition, position) => (condition.Metering.Find(DataType.Vf)?.ConditionItems ?? [])
            .Select(point => (point.PointId, Title: string.IsNullOrWhiteSpace(condition.Name) ? $"LIV {position + 1}" : condition.Name)))
        .ToDictionary(entry => entry.PointId, entry => entry.Title);

    internal static string? PointLabel(string source, Guid point, string? label, IReadOnlyDictionary<Guid, string> vfConditions)
        => source == VfPoint.SourceId && vfConditions.TryGetValue(point, out var title) ? $"{title} · {label ?? "Vf"}" : label;

    public static IReadOnlyList<GradeMetricDefinition> Metrics(StationCondition station)
    {
        var language = Language.LangService.Instance;
        var sources = PointSourceCatalogue.Sources.ToDictionary(s => s.Id,
            s => PointSourceCatalogue.Points(station, s));
        var vfConditions = VfConditionTitles(station);
        var result = new List<GradeMetricDefinition>();
        foreach (var member in ResultMetadata.AllFields.Where(field => field.IsRuleMetric))
        {
            var display = language.TranslateDisplay(member.DisplayName);
            var label = member.Unit.Length == 0 ? display : $"{display} / {member.Unit}";
            var header = language.TranslateDisplay(member.DefaultHeader);
            if (member.Collection is not { } collection)
            {
                result.Add(new(new(member.MetricId), member.MemberPath, label, header, label,
                    member.MemberPath, "scalar", language.GetValue("UiScalarProperties"), null, null));
                continue;
            }
            var points = sources[collection.SourceId];
            // 只有一个 LIV 节点时省略展示层级，规则仍绑定同一个 PointId。
            var flattenLiv = collection.Id == LivScanResult.SourceId && points.Count == 1;
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                if (point is WavelengthDifferenceRule { IsEnabled: false })
                    continue;
                var name = string.IsNullOrWhiteSpace(point.Name) ? $"{collection.DisplayName} {i + 1}" : point.Name;
                name = PointLabel(collection.SourceId, point.PointId, name, vfConditions)!;
                var condition = point.Describe();
                if (!string.IsNullOrWhiteSpace(condition) && condition != name) name += " · " + condition;
                var defaultIdentifier = points.Count == 1 ? header : $"{header}{i + 1}";
                result.Add(new(new(member.MetricId, collection.Id, point.PointId), member.MemberPath, label,
                    defaultIdentifier, flattenLiv ? label : $"{name} · {label}", $"{collection.PropertyPath}[{i}].{member.MemberPath}",
                    collection.Id, collection.DisplayName, flattenLiv ? null : $"{collection.Id}/{point.PointId:D}",
                    flattenLiv ? null : name));
            }
        }
        return result;
    }
}
