using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using BarChip.Flow.Scripting;
using System.Collections.ObjectModel;
using System.Diagnostics;
using FlowEngine;

namespace BarChip.Flow.Runtime;

public sealed class FlowConfigurationException(IReadOnlyList<FlowIssue> issues, Exception? innerException = null)
    : InvalidOperationException(string.Join(Environment.NewLine, issues.Select(i => i.Message)), innerException)
{
    public IReadOnlyList<FlowIssue> Issues { get; } = issues;
}

/// <summary>构建时冻结整张图，运行时根据节点结果选择后续连线。</summary>
public sealed class FlowDefinitionBuilder(ActionCatalog catalog, CSharpScriptService scripts)
{
    public FlowExecutionPlan BuildPlan(FlowConfiguration configuration, Func<Type, IFlowAction> actionFactory,
        IProgress<FlowNodeRunProgress>? progress = null, CancellationToken cancellationToken = default,
        FlowActionScope actionScope = FlowActionScope.Station,
        FlowExecutionFilter? executionFilter = null)
    {
        var snapshot = configuration.Clone();
        bool ShouldExecute(FlowNode node) => executionFilter?.ShouldExecute(node) ?? node.IsEnabled();
        var issues = new FlowValidator(catalog, scripts).Validate(snapshot, true, cancellationToken, actionScope, ShouldExecute);
        if (issues.Count > 0) throw new FlowConfigurationException(issues);
        var actions = new Dictionary<Guid, IFlowAction>();
        var metadata = new Dictionary<Guid, FlowActionAttribute>();
        foreach (var node in snapshot.Nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var descriptor = catalog.Find(node.GetActionId())!;
            var parameters = new Dictionary<string, object?>();
            foreach (var parameter in descriptor.Parameters)
            {
                var text = descriptor.IsParameterVisible(parameter, node)
                    ? node.Parameters.GetValueOrDefault(parameter.Key, parameter.DefaultText)
                    : parameter.DefaultText;
                parameter.TryConvert(text, out var value, out _);
                parameters.Add(parameter.Key, value);
            }
            IFlowAction? inner = null;
            var shouldExecute = ShouldExecute(node);
            if (shouldExecute && node.Mode == FlowExecutionMode.BuiltIn)
            {
                try
                {
                    inner = actionFactory(descriptor.ActionType);
                    if (!descriptor.ActionType.IsInstanceOfType(inner)) throw new InvalidOperationException("Action 工厂返回了错误类型。");
                    foreach (var parameter in descriptor.Parameters) parameter.Property.SetValue(inner, parameters[parameter.Key]);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                { throw new FlowConfigurationException([new FlowIssue($"无法准备节点“{node.Name}”，请检查配置。", node.Id)], ex); }
            }
            actions[node.Id] = new ConfiguredAction(node, shouldExecute, inner, scripts, new ReadOnlyDictionary<string, object?>(parameters), progress);
            metadata[node.Id] = descriptor.Metadata;
        }
        return new(snapshot, actions, metadata, progress, actionScope, executionFilter);
    }

    public StationDefinition BuildStation(FlowConfiguration configuration, string stationName,
        Func<Type, IFlowAction> actionFactory, object? stationSettings = null,
        IProgress<FlowNodeRunProgress>? progress = null, CancellationToken cancellationToken = default,
        FlowActionScope actionScope = FlowActionScope.Station)
    {
        var plan = BuildPlan(configuration, actionFactory, progress, cancellationToken, actionScope);
        var station = new StationDefinition(stationName);
        if (stationSettings is not null) station.WithSettings(stationSettings);
        return station.Add(plan.CreateGraphAction()).WithCompletion(plan.CreateCompletionAction());
    }

    private sealed class ConfiguredAction(FlowNode node, bool shouldExecute, IFlowAction? inner, CSharpScriptService scripts,
        IReadOnlyDictionary<string, object?> parameters, IProgress<FlowNodeRunProgress>? progress) : IFlowAction
    {
        public string Name => node.Name;
        public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!shouldExecute)
            {
                progress?.Report(new(node.Id, node.Name, FlowNodeRunState.Skipped, TimeSpan.Zero));
                return;
            }
            var watch = Stopwatch.StartNew();
            void Report(FlowNodeRunState state, string? error = null)
                => progress?.Report(new(node.Id, node.Name, state, watch.Elapsed, error));
            Report(FlowNodeRunState.Running);
            try
            {
                if (node.Mode == FlowExecutionMode.Script)
                    await scripts.ExecuteAsync(node.Script, context, parameters, cancellationToken).ConfigureAwait(false);
                else await inner!.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                Report(context.SelectedOutput == FlowOutput.ConditionNotMet
                    ? FlowNodeRunState.ConditionNotMet : FlowNodeRunState.Completed);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            { Report(FlowNodeRunState.Cancelled); throw; }
            catch (Exception ex)
            {
                Report(FlowNodeRunState.Failed, ex.GetBaseException().Message);
                if (context is FlowNodeExecutionContext nodeContext) nodeContext.ReportedFailure = ex;
                throw;
            }
        }
    }
}
