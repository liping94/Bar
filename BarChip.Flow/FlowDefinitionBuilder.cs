using System.Collections.ObjectModel;
using System.Diagnostics;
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
        Func<Type, IFlowAction> actionFactory, object? stationSettings = null,
        IProgress<FlowNodeRunProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var snapshot = configuration.Clone();
        var validator = new FlowValidator(catalog, scripts);
        var issues = validator.Validate(snapshot, true, cancellationToken);
        if (issues.Count > 0) throw new FlowConfigurationException(issues);
        var station = new StationDefinition(stationName);
        if (stationSettings is not null) station.WithSettings(stationSettings);
        var map = snapshot.Nodes.ToDictionary(node => node.Id);
        var next = snapshot.Connections.ToDictionary(edge => edge.SourceId, edge => edge.TargetId);
        var node = snapshot.Nodes.Single(n => n.Kind == FlowNodeKind.Start);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node.HasExecution()) station.Add(BuildAction(node));
            if (!next.TryGetValue(node.Id, out var nextId)) break;
            node = map[nextId];
        }
        return station;

        IFlowAction BuildAction(FlowNode node)
        {
            var descriptor = catalog.Find(node.GetActionId());
            var parameters = new Dictionary<string, object?>();
            foreach (var parameter in descriptor?.Parameters ?? Array.Empty<FlowParameterDescriptor>())
            {
                var text = node.Parameters.TryGetValue(parameter.Key, out var saved) ? saved : parameter.DefaultText;
                parameter.TryConvert(text, out var value, out _);
                parameters.Add(parameter.Key, value);
            }
            IFlowAction? inner = null;
            if (node.Mode == FlowExecutionMode.BuiltIn)
            {
                try
                {
                    inner = actionFactory(descriptor!.ActionType);
                    if (!descriptor.ActionType.IsInstanceOfType(inner)) throw new InvalidOperationException("Action 工厂返回了错误类型。");
                    foreach (var parameter in descriptor.Parameters)
                        parameter.Property.SetValue(inner, parameters[parameter.Key]);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new FlowConfigurationException(new[] { new FlowIssue($"节点“{node.Name}”创建或参数赋值失败：{ex.GetBaseException().Message}", node.Id) });
                }
            }
            return new ConfiguredAction(node, inner, scripts, new ReadOnlyDictionary<string, object?>(parameters), progress);
        }
    }

    private sealed class ConfiguredAction(FlowNode node, IFlowAction? inner, CSharpScriptService scripts,
        IReadOnlyDictionary<string, object?> parameters, IProgress<FlowNodeRunProgress>? progress) : IFlowAction
    {
        public string Name => node.Name;
        public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
        {
            var watch = Stopwatch.StartNew();
            void Report(FlowNodeRunState state, string? error = null)
                => progress?.Report(new FlowNodeRunProgress(node.Id, node.Name, state, watch.Elapsed, error));
            Report(FlowNodeRunState.Running);
            try
            {
                if (node.Mode == FlowExecutionMode.Script)
                    await scripts.ExecuteAsync(node.Script, context, parameters, cancellationToken).ConfigureAwait(false);
                else await inner!.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                Report(FlowNodeRunState.Completed);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            { Report(FlowNodeRunState.Cancelled); throw; }
            catch (Exception ex)
            { Report(FlowNodeRunState.Failed, ex.GetBaseException().Message); throw; }
        }
    }
}
