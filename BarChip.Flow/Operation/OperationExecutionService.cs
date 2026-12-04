using BarChip.Flow.Configuration;
using BarChip.Common.Models;
using BarChip.Flow.Actions;
using BarChip.Flow.Runtime;
using BarChip.Flow.Preflight;
using FlowEngine;
using System.Globalization;

namespace BarChip.Flow.Operation;

/// <summary>开始处理后，每颗 Chip 按出口遍历流程；结束处理由引擎单独执行。</summary>
public sealed class OperationExecutionService(FlowRuntimeServices services)
{
    /// <summary>创建保存图的生产预检运行器，确认图内节点可用于正式运行。</summary>
    public ProcessRunner<ProductionPreflightData> CreatePreflightRunner(FlowConfiguration graph, string name,
        object common, IFlowLogger logger, CancellationToken cancellationToken)
    {
        var issues = ProductionPreflight.FindUnavailableActions(services, graph).ToArray();
        if (issues.Length > 0) throw new FlowConfigurationException(issues);
        return ProductionPreflight.CreateRunner(services, graph, name, common, null, logger, cancellationToken);
    }

    /// <summary>验证并准备宿主已捕获的工位快照；整个任务共用测量点和生产判定计划。</summary>
    public OperationStationPlan PrepareStation(IOperationStationSettings snapshot, CancellationToken cancellationToken,
        bool trial = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var graph = snapshot.FlowConfiguration ?? throw new InvalidOperationException($"{snapshot.StationName} 未配置流程。");
        var issues = services.Validator.Validate(graph, true, cancellationToken);
        if (issues.Count != 0) throw new FlowConfigurationException(issues);

        var settings = snapshot.TestSettings;
        settings.PrepareForRun();
        var points = PointSourceCatalogue.Capture(settings);
        foreach (var node in graph.Nodes.Where(node => node.IsEnabled()))
        {
            var metadata = services.Catalog.Find(node.GetActionId())!.Metadata;
            if (metadata.Availability == FlowActionAvailability.Unimplemented)
                throw new FlowConfigurationException([new($"节点“{node.Name}”的动作不可用，请更换或停用此节点。", node.Id)]);
            if (node.Kind == FlowNodeKind.Action && metadata.PointSource is { } sourceId
                && !points.Sources.Any(source => source.Id == sourceId))
                throw new FlowConfigurationException([new($"节点“{node.Name}”引用了不存在的测量来源：{sourceId}。", node.Id)]);
            if (node.GetActionId() != LivScanAction.ActionId) continue;

            if (node.Kind != FlowNodeKind.Action)
                throw new FlowConfigurationException([new($"节点“{node.Name}”须作为单颗 Chip 的动作执行。", node.Id)]);
            try
            {
                // 通用流程校验已确认 Index 是正整数，此处检查它是否指向本工位的条件。
                var index = int.Parse(node.Parameters[nameof(LivScanAction.Index)]!, CultureInfo.InvariantCulture);
                var condition = settings.GetLivCondition(index);
                if (node.Mode == FlowExecutionMode.BuiltIn) _ = LivScanAction.ScanCount(condition, index);
            }
            catch (InvalidOperationException ex)
            {
                throw new FlowConfigurationException([new($"节点“{node.Name}”：{ex.Message}", node.Id)]);
            }
        }
        var plan = new OperationStationPlan(snapshot, graph, points);
        // 生产在接触设备前检查判定规则，试运行在首次显式评价时检查。
        if (!trial) _ = plan.Evaluation;
        return plan;
    }

    public ProcessRunner<OperationRunData> CreateRunner(OperationRunData data, object? common,
        IProgress<FlowNodeRunProgress> progress, IFlowLogger logger,
        IProgress<OperationChipMeasurement>? measurements, CancellationToken cancellationToken, FlowRunScope? scope = null,
        Func<OperationChipMeasurement, Task>? commit = null, bool trial = false)
    {
        var stationPlan = data.StationPlan;
        var plan = services.Builder.BuildPlan(stationPlan.Flow, services.CreateAction, progress, cancellationToken, scope);
        var station = new StationDefinition(stationPlan.Station.StationName).WithSettings(stationPlan.Station)
            .Add(new ProductionGraphAction(plan, stationPlan, measurements, commit, trial))
            .WithCompletion(plan.CreateCompletionAction());
        var process = new ProcessDefinition(station.Name).Add(station);
        if (common is not null) process.WithCommonSettings(common);
        return new(process, logger);
    }

    private sealed class ProductionGraphAction(FlowExecutionPlan plan, OperationStationPlan stationPlan,
        IProgress<OperationChipMeasurement>? measurements, Func<OperationChipMeasurement, Task>? commit, bool trial) : IFlowAction
    {
        public string Name => "Bar 流程";
        public async Task ExecuteAsync(IProcessContext context, CancellationToken token)
        {
            var data = context.GetData<OperationRunData>();
            if (!ReferenceEquals(data.StationPlan, stationPlan))
                throw new InvalidOperationException("运行数据与准备好的工位计划不一致。");
            var state = new FlowGraphState();
            var entry = await plan.ExecuteNodeAsync(plan.StartId, context, state, token);
            var normal = plan.NormalPath(entry);
            // 开始、结束每根 Bar 各一次；普通节点（包括信号）每颗 Chip 到达时执行。
            for (var chip = 1; chip <= data.ChipCount && !context.IsEndRequested; chip++)
            {
                await context.WaitIfPausedAsync(token);
                token.ThrowIfCancellationRequested();
                data.BeginChip(chip);
                // 每颗 Chip 独立选路；保留最近异常，供恢复节点与结束处理读取。
                state.OnAlternativePath = false;
                var id = entry;
                while (id != plan.EndId && !context.IsEndRequested)
                {
                    if (normal.Contains(id)) state.OnAlternativePath = false;
                    var current = id;
                    // 只登记实际经过的 CSV；整根 Bar 完整成功后统一导出。
                    id = IsDeferredCsv(current)
                        ? await DeferCsv(current, state)
                        : await plan.ExecuteNodeAsync(current, context, state, token, child => ExecuteChipNode(current, child));
                }
                if (context.IsEndRequested) return;
                // 分支在结束前汇合可继续下一颗；直接到结束则停止当前 Bar 的剩余 Chip。
                if (state.OnAlternativePath)
                {
                    context.EndFlow(state.LastError is null ? "条件分支结束本轮流程。" : "异常处理路线结束本轮流程。");
                    return;
                }
                token.ThrowIfCancellationRequested();
                if (!trial) data.EvaluateResult(token);
                var measurement = data.Capture();
                // 必须等待提交，保证结束处理及导出读取到完整结果，也限制待提交数据数量。
                if (!trial && commit is not null) await commit(measurement).ConfigureAwait(false);
                measurements?.Report(measurement);
            }

            bool IsDeferredCsv(Guid nodeId) => plan.Nodes[nodeId].GetActionId() == Actions.CsvExportAction.Id
                && plan.Nodes[nodeId].Mode == FlowExecutionMode.BuiltIn;

            Task<Guid> DeferCsv(Guid nodeId, FlowGraphState graphState)
            {
                // 回调只在启用且真正经过该节点时执行，试运行明确说明没有验证报告导出。
                return plan.ExecuteNodeAsync(nodeId, context, graphState, token, child =>
                {
                    if (trial) child.Log("试运行跳过 CSV 报告导出；完整报告请从生产页面生成。");
                    else data.DeferredCsvNodeId ??= nodeId;
                    return Task.CompletedTask;
                });
            }

            async Task ExecuteChipNode(Guid nodeId, IProcessContext child)
            {
                var node = plan.Nodes[nodeId];
                var metadata = plan.Metadata[nodeId];
                var scanCount = OperationChartIdentity.ScanCount(node);
                for (var scan = 1; scan <= scanCount; scan++)
                {
                    data.BeginAction(node.GetActionId(), node.Id, scan);
                    try
                    {
                        if (metadata.PointSource is { } sourceId)
                        {
                            foreach (var point in data.PointPlan.Points(sourceId))
                            {
                                data.CurrentPoint = point;
                                await Execute();
                                if (context.IsEndRequested) return;
                            }
                        }
                        else await Execute();
                    }
                    finally { data.EndAction(); }
                    if (context.IsEndRequested) return;
                }

                async Task Execute()
                {
                    await child.WaitIfPausedAsync(token);
                    token.ThrowIfCancellationRequested();
                    data.BeginMeasurement();
                    try
                    {
                        await plan.Actions[nodeId].ExecuteAsync(child, token);
                        token.ThrowIfCancellationRequested();
                        // 主动结束先于曲线与合格判定，避免把未测完误报为“缺少曲线”。
                        if (context.IsEndRequested)
                        {
                            data.EndMeasurement(OperationChartState.Cancelled);
                            return;
                        }
                        if (metadata.RequiresCurve && !data.HasCurve(data.CurrentChartKey))
                            throw new InvalidOperationException($"{metadata.Name} {data.CurrentPoint?.Name} 未返回曲线数据。");
                        data.EndMeasurement(OperationChartState.Completed);
                    }
                    catch (OperationCanceledException)
                    {
                        data.EndMeasurement(OperationChartState.Cancelled);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        data.EndMeasurement(OperationChartState.Failed, ex.GetBaseException().Message);
                        throw;
                    }
                }
            }
        }
    }
}
