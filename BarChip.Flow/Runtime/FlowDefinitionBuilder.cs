using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using BarChip.Flow.Scripting;
using System.Collections.ObjectModel;
using System.Diagnostics;
using FlowEngine;

namespace BarChip.Flow.Runtime;

/// <summary>
/// 初始化 FlowConfigurationException 实例。
/// </summary>
/// <param name="issues">校验问题集合。</param>
public sealed class FlowConfigurationException(IReadOnlyList<FlowIssue> issues)
    : InvalidOperationException(string.Join(Environment.NewLine, issues.Select(i => i.Message)))
{
    /// <summary>
    /// 校验问题集合。
    /// </summary>
    public IReadOnlyList<FlowIssue> Issues { get; } = issues;
}

/// <summary>
/// 每次构建生成独立节点快照和 Action 实例；工厂必须按瞬态方式创建 Action。
/// </summary>
/// <param name="catalog">动作或配置目录。</param>
/// <param name="scripts">C# 脚本服务。</param>
public sealed class FlowDefinitionBuilder(ActionCatalog catalog, CSharpScriptService scripts)
{
    /// <summary>
    /// 将工位配置转换为可执行的工位定义。
    /// </summary>
    /// <param name="configuration">配置信息。</param>
    /// <param name="stationName">工位名称。</param>
    /// <param name="actionFactory">动作实例工厂。</param>
    /// <param name="stationSettings">工位配置。</param>
    /// <param name="progress">执行进度。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>按连接顺序构建的可执行工位定义。</returns>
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

    /// <summary>
    /// 初始化 ConfiguredAction 实例。
    /// </summary>
    /// <param name="node">流程节点。</param>
    /// <param name="inner">底层对象或原始异常。</param>
    /// <param name="scripts">C# 脚本服务。</param>
    /// <param name="parameters">配置参数。</param>
    /// <param name="progress">执行进度。</param>
    private sealed class ConfiguredAction(FlowNode node, IFlowAction? inner, CSharpScriptService scripts,
        IReadOnlyDictionary<string, object?> parameters, IProgress<FlowNodeRunProgress>? progress) : IFlowAction
    {
        /// <summary>
        /// 名称。
        /// </summary>
        public string Name => node.Name;
        /// <summary>
        /// 异步执行当前操作。
        /// </summary>
        /// <param name="context">执行上下文。</param>
        /// <param name="cancellationToken">用于取消操作的令牌。</param>
        /// <returns>表示异步操作完成的任务。</returns>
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
