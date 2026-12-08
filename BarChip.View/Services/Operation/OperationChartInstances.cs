using BarChip.Common.Models;
using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using BarChip.Flow.Operation;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services.Plots;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Services.Operation;

/// <summary>
/// 由流程节点和工位曲线类型关联生成图表，不为新 Action 添加业务分支。
/// </summary>
public static class OperationChartInstances
{
    internal const string SpectrumPointSource = OsaPoint.SourceId;
    private static readonly Lazy<ActionCatalog> BuiltIns = new(() => new ActionCatalog());

    private readonly record struct ChartDescription(OperationChartTarget Target, string ActionId, Guid NodeId,
        MeasurementPoint? Point, bool IsSpectrum, PlotTypeDefinition Type);

    /// <summary>
    /// 按工位流程节点与曲线来源关联创建独立图表实例。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <param name="types">类型集合。</param>
    /// <param name="catalog">动作或配置目录。</param>
    /// <param name="plotTypes">曲线类型配置。</param>
    /// <returns>基于工位流程和曲线关联创建的图表实例集合。</returns>
    public static IReadOnlyList<OperationChartViewModel> Create(StationCondition station,
        IReadOnlyList<PlotTypeDefinition> types, ActionCatalog? catalog = null, PlotTypeConfigurationService? plotTypes = null)
    {
        return Describe(station, types, catalog ?? BuiltIns.Value, PointSourceCatalogue.Capture(station)).Select(chart =>
        {
            var target = chart.Target;
            var type = chart.Type;
            return new OperationChartViewModel(target.Key, target.Title, target.ChartTypeName,
                type.Axes.FirstOrDefault(a => a.Direction == PlotAxisDirection.X)?.Title ?? "X",
                type.Axes.FirstOrDefault(a => a.Direction == PlotAxisDirection.Y)?.Title ?? "Y")
            {
                PlotTypes = plotTypes, PlotConfigId = type.ConfigId, ActionId = chart.ActionId, NodeId = chart.NodeId,
                ScanNumber = target.ScanNumber, IsSpectrum = chart.IsSpectrum,
                NodeName = target.NodeName, PointId = chart.Point?.PointId, PointName = target.PointName ?? "",
                PointPosition = chart.Point?.Position ?? 0, ComparisonEnabled = type.ComparisonEnabled, ComparisonName = type.Name,
                StationName = station.Info?.Description ?? "", StationLabelColor = station.Info?.LabelColor ?? StationLabelColors.ForIndex(0),
                ConfigurationSnapshot = type.Snapshot()
            };
        }).ToList();
    }

    /// <summary>为运行时捕获与界面一致的图表名称、轮次和点位，不创建图表控件或 ViewModel。</summary>
    internal static IReadOnlyList<OperationChartTarget> CreateTargets(StationCondition station,
        IReadOnlyList<PlotTypeDefinition> types, ActionCatalog catalog, PointPlan points) =>
        Array.AsReadOnly(Describe(station, types, catalog, points, enabledOnly: true).Select(chart => chart.Target).ToArray());

    private static IEnumerable<ChartDescription> Describe(StationCondition station,
        IReadOnlyList<PlotTypeDefinition> types, ActionCatalog catalog, PointPlan points, bool enabledOnly = false)
    {
        var language = Language.LangService.Instance;
        foreach (var node in station.FlowConfiguration?.Nodes.Where(n => n.Kind == FlowNodeKind.Action) ?? Enumerable.Empty<FlowNode>())
        {
            if (enabledOnly && !node.IsEnabled()) continue;
            var actionId = node.GetActionId();
            if (catalog.Find(actionId) is not { } action) continue;
            var pointSource = action.Metadata.PointSource;
            var type = types.FirstOrDefault(t => t.ActionIds.Contains(actionId, StringComparer.Ordinal));
            if (type is null) continue;
            var count = OperationChartIdentity.ScanCount(node, action.Metadata);
            var name = string.IsNullOrWhiteSpace(node.Name) ? type.Name : node.Name;
            IReadOnlyList<MeasurementPoint?> chartPoints;
            if (pointSource is null) chartPoints = [null];
            else chartPoints = points.Points(pointSource);
            for (var scan = 1; scan <= count; scan++)
            foreach (var point in chartPoints)
            {
                var title = point is not null ? $"{name} · {point.Name}" : name;
                if (count > 1) title = language.Format("Ui0Run1", title, scan);
                var target = new OperationChartTarget(OperationChartIdentity.Create(actionId, node.Id, scan, point?.PointId),
                    title, type.Name, name, scan, point?.Name);
                yield return new(target, actionId, node.Id, point, pointSource == SpectrumPointSource, type);
            }
        }
    }
}
