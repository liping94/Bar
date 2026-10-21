using System.Collections.ObjectModel;
using FlowEngine;

namespace BarChip.Flow;

public sealed class FlowConfigurationException(IReadOnlyList<FlowIssue> issues)
    : InvalidOperationException(string.Join(Environment.NewLine, issues.Select(i => i.Message)))
{
    public IReadOnlyList<FlowIssue> Issues { get; } = issues;
}

/// <summary>每次构建生成独立节点快照和 Action 实例；工厂必须按瞬态方式创建 Action。</summary>
public sealed class FlowDefinitionBuilder(ActionCatalog catalog, CSharpScriptService scripts)
{
    public StationDefinition BuildStation(FlowConfiguration configuration, string stationName,
        Func<Type, IFlowAction> actionFactory, object? stationSettings = null)
    {
        var snapshot = configuration.Clone();
        var validator = new FlowValidator(catalog, scripts);
        var issues = validator.Validate(snapshot);
        if (issues.Count > 0) throw new FlowConfigurationException(issues);
        var station = new StationDefinition(stationName);
        if (stationSettings is not null) station.WithSettings(stationSettings);
        var map = snapshot.Nodes.ToDictionary(node => node.Id);
        var next = snapshot.Connections.ToDictionary(edge => edge.SourceId, edge => edge.TargetId);
        var node = snapshot.Nodes.Single(n => n.Kind == FlowNodeKind.Start);
        while (next.TryGetValue(node.Id, out var nextId))
        {
            node = map[nextId];
            if (node.Kind == FlowNodeKind.End) break;
            var descriptor = catalog.Find(node.ActionId)!;
            var parameters = new Dictionary<string, object?>();
            foreach (var parameter in descriptor.Parameters)
            {
                var text = node.Parameters.TryGetValue(parameter.Key, out var saved) ? saved : parameter.DefaultText;
                parameter.TryConvert(text, out var value, out _);
                parameters.Add(parameter.Key, value);
            }
            IFlowAction? inner = null;
            if (node.Mode == FlowExecutionMode.BuiltIn)
            {
                inner = actionFactory(descriptor.ActionType);
                if (!descriptor.ActionType.IsInstanceOfType(inner)) throw new InvalidOperationException("Action 工厂返回了错误类型。");
                foreach (var parameter in descriptor.Parameters)
                    parameter.Property.SetValue(inner, parameters[parameter.Key]);
            }
            station.Add(new ConfiguredAction(node, inner, scripts, new ReadOnlyDictionary<string, object?>(parameters)));
        }
        return station;
    }

    private sealed class ConfiguredAction(FlowNode node, IFlowAction? inner, CSharpScriptService scripts,
        IReadOnlyDictionary<string, object?> parameters) : IFlowAction
    {
        public string Name => node.Name;
        public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken) =>
            node.Mode == FlowExecutionMode.Script
                ? scripts.ExecuteAsync(node.Script, context, parameters, cancellationToken)
                : inner!.ExecuteAsync(context, cancellationToken);
    }
}
