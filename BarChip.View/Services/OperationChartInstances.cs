using BarChip.Flow;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.ViewModels;

namespace BarChip.View.Services;

/// <summary>由流程节点和公共类型关联生成图表，不为新 Action 添加业务分支。</summary>
public static class OperationChartInstances
{
    private static readonly Lazy<ActionCatalog> BuiltIns = new(() => new ActionCatalog());
    public static IReadOnlyList<OperationChartViewModel> Create(StationCondition station,
        IReadOnlyList<PlotTypeDefinition> types, ActionCatalog? catalog = null)
    {
        catalog ??= BuiltIns.Value;
        var result = new List<OperationChartViewModel>();
        foreach (var node in station.FlowConfiguration?.Nodes.Where(n => n.Kind == FlowNodeKind.Action) ?? Enumerable.Empty<FlowNode>())
        {
            var actionId = node.GetActionId();
            if (catalog.Find(actionId) is null) continue;
            var type = types.FirstOrDefault(t => t.ActionIds.Contains(actionId, StringComparer.Ordinal));
            if (type is null) continue;
            var count = OperationChartIdentity.ScanCount(node);
            for (var scan = 1; scan <= count; scan++)
            {
                if (actionId == "builtin.osa")
                    foreach (var point in OperationExecutionService.SpectralPoints(station)) Add(scan, point);
                else Add(scan, null);
            }

            void Add(int scan, OperationSpectralPoint? point)
            {
                var name = string.IsNullOrWhiteSpace(node.Name) ? type.Name : node.Name;
                var title = point is not null ? $"{name} · {point.Name}" : count > 1 ? $"{name} · 第 {scan} 次" : name;
                result.Add(new(OperationChartIdentity.Create(actionId, node.Id, scan, point?.PointId), title,
                    type.Name, type.Axes.FirstOrDefault(a => a.Direction == PlotAxisDirection.X)?.Title ?? "X",
                    type.Axes.FirstOrDefault(a => a.Direction == PlotAxisDirection.Y)?.Title ?? "Y")
                {
                    PlotConfigId = type.ConfigId, ActionId = actionId, NodeId = node.Id, ScanNumber = scan,
                    ComparisonEnabled = type.ComparisonEnabled, ComparisonName = type.Name,
                    ConfigurationSnapshot = type.Snapshot()
                });
            }
        }
        return result;
    }
}
