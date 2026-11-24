using BarChip.Common.Serialization;
using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using BarChip.Flow.Operation;
using BarChip.View.Services.Plots;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Services.Operation;

/// <summary>
/// 由流程节点和工位曲线类型关联生成图表，不为新 Action 添加业务分支。
/// </summary>
public static class OperationChartInstances
{
    private static readonly Lazy<ActionCatalog> BuiltIns = new(() => new ActionCatalog());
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
        catalog ??= BuiltIns.Value;
        var result = new List<OperationChartViewModel>();
        var points = PointSourceCatalogue.Capture(station);
        foreach (var node in station.FlowConfiguration?.Nodes.Where(n => n.Kind == FlowNodeKind.Action) ?? Enumerable.Empty<FlowNode>())
        {
            var actionId = node.GetActionId();
            if (catalog.Find(actionId) is null) continue;
            var type = types.FirstOrDefault(t => t.ActionIds.Contains(actionId, StringComparer.Ordinal));
            if (type is null) continue;
            var count = OperationChartIdentity.ScanCount(node);
            for (var scan = 1; scan <= count; scan++)
            {
                if (catalog.Find(actionId)!.Metadata.PointSource is { } sourceId)
                    foreach (var point in points.Points(sourceId)) Add(scan, point);
                else Add(scan, null);
            }

            void Add(int scan, MeasurementPoint? point)
            {
                var name = string.IsNullOrWhiteSpace(node.Name) ? type.Name : node.Name;
                var title = point is not null ? $"{name} · {point.Name}" : name;
                if (count > 1) title = Language.LangService.Instance.Format("Ui0Run1", title, scan);
                result.Add(new(OperationChartIdentity.Create(actionId, node.Id, scan, point?.PointId), title,
                    type.Name, type.Axes.FirstOrDefault(a => a.Direction == PlotAxisDirection.X)?.Title ?? "X",
                    type.Axes.FirstOrDefault(a => a.Direction == PlotAxisDirection.Y)?.Title ?? "Y")
                {
                    PlotTypes = plotTypes, PlotConfigId = type.ConfigId, ActionId = actionId, NodeId = node.Id, ScanNumber = scan,
                    NodeName = name, PointId = point?.PointId, PointName = point?.Name ?? "", PointPosition = point?.Position ?? 0,
                    ComparisonEnabled = type.ComparisonEnabled, ComparisonName = type.Name,
                    StationName = station.Info?.Description ?? "", StationLabelColor = station.Info?.LabelColor ?? StationLabelColors.ForIndex(0),
                    ConfigurationSnapshot = type.Snapshot()
                });
            }
        }
        return result;
    }
}
