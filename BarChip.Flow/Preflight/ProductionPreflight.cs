using BarChip.Flow.Actions;
using BarChip.Flow.Configuration;
using BarChip.Flow.Runtime;
using FlowEngine;

namespace BarChip.Flow.Preflight;

public static class ProductionPreflight
{
    /// <summary>预检草稿保存和正式启动共用同一套动作可用性检查。</summary>
    public static IEnumerable<FlowIssue> FindUnavailableActions(FlowRuntimeServices services, FlowConfiguration graph)
        => (graph.Nodes ?? []).Where(node => node is not null && node.IsEnabled()
                                                              && node.Mode == FlowExecutionMode.BuiltIn
                                                              && services.Catalog.Find(node.GetActionId()) is { Metadata.Availability: not FlowActionAvailability.Production })
            .Select(node => new FlowIssue($"节点“{node.Name}”的动作不可用于正式预检。", node.Id));

    public static FlowConfiguration CreateDefault()
    {
        var graph = FlowConfiguration.CreateEmpty();
        var start = graph.Nodes[0];
        var end = graph.Nodes[1];
        graph.Zoom = 0.78;
        start.X = 320;
        var hardware = new FlowNode { ActionId = HardwareConnectionAction.Id, Name = "硬件连接", X = 540, Y = 120 };
        var temperature = new FlowNode { ActionId = TemperatureCheckAction.Id, Name = "温度检测", X = 760, Y = 120 };
        var organize = new FlowNode { ActionId = OrganizeStartupAction.Id, Name = "组织启动", X = 980, Y = 120 };
        end.X = 1200;
        end.Y = 280;
        graph.Nodes.InsertRange(1, [hardware, temperature, organize]);
        graph.Connections.AddRange([
           Link(start, hardware),
            Link(hardware, temperature), Link(hardware, end, FlowOutput.ConditionNotMet), Link(hardware, end, FlowOutput.Error),
            Link(temperature, organize), Link(temperature, end, FlowOutput.ConditionNotMet), Link(temperature, end, FlowOutput.Error),
            Link(organize, end), Link(organize, end, FlowOutput.ConditionNotMet), Link(organize, end, FlowOutput.Error)
        ]);
        return graph;

        static FlowConnection Link(FlowNode source, FlowNode target, FlowOutput output = FlowOutput.Success)
            => new() { SourceId = source.Id, SourceOutput = output, TargetId = target.Id };
    }

    /// <summary>在试运行和正式启动中构建同一种预检运行器。</summary>
    public static ProcessRunner<ProductionPreflightData> CreateRunner(FlowRuntimeServices services, FlowConfiguration graph,
        string name, object commonSettings, IProgress<FlowNodeRunProgress>? progress, IFlowLogger? logger,
        CancellationToken cancellationToken)
    {
        var plan = services.Builder.BuildPlan(graph, services.CreateAction, progress, cancellationToken,
            actionScope: FlowActionScope.Preflight);
        var station = new StationDefinition(name).Add(plan.CreateGraphAction()).WithCompletion(plan.CreateCompletionAction());
        return new ProcessRunner<ProductionPreflightData>(new ProcessDefinition(name).Add(station).WithCommonSettings(commonSettings), logger);
    }
}
