using BarChip.Flow.Configuration;
using BarChip.Common.Models;
using BarChip.Common.Serialization;
using BarChip.Flow.Runtime;
using FlowEngine;

namespace BarChip.Flow.Operation;

/// <summary>开始处理后，每颗 Chip 按出口遍历流程；结束处理由引擎单独执行。</summary>
public sealed class OperationExecutionService(FlowRuntimeServices services)
{
    public void Validate<TStation>(TStation station, CancellationToken cancellationToken = default)
        where TStation : class, IOperationStationSettings => ValidateStation(station, cancellationToken);

    /// <summary>根据启用的内置动作推导记录标识，模拟采样保留在 Action 内部。</summary>
    public bool UsesDemonstration(IOperationStationSettings station) => station.FlowConfiguration!.Nodes.Any(n =>
        n.IsEnabled() && n.Mode == FlowExecutionMode.BuiltIn
        && services.Catalog.Find(n.GetActionId())?.Metadata.Availability == FlowActionAvailability.Demonstration);

    private (GradeEvaluationPlan Grading, QualificationEvaluationPlan Qualification) ValidateStation<TStation>(
        TStation station, CancellationToken cancellationToken) where TStation : class, IOperationStationSettings
    {
        ValidateFlow(station, cancellationToken);
        GradeEvaluationPlan grading;
        QualificationEvaluationPlan qualification;
        try { grading = station.CreateGradePlan(); }
        catch (InvalidOperationException ex) { throw new InvalidOperationException($"分档配置无效：{ex.Message}", ex); }
        try { qualification = station.CreateQualificationPlan(); }
        catch (InvalidOperationException ex) { throw new InvalidOperationException($"合格条件无效：{ex.Message}", ex); }
        return (grading, qualification);
    }

    // 试运行同样检查流程、动作及测量点；尚未完成的结果判定配置不阻止调试采集。
    private void ValidateFlow<TStation>(TStation station, CancellationToken cancellationToken)
        where TStation : class, IOperationStationSettings
    {
        ArgumentNullException.ThrowIfNull(station);
        if (station.FlowConfiguration is null) throw new InvalidOperationException($"{station.StationName} 未配置流程。");
        var issues = services.Validator.Validate(station.FlowConfiguration, true, cancellationToken);
        if (issues.Count != 0) throw new FlowConfigurationException(issues);
        foreach (var node in station.FlowConfiguration.Nodes.Where(n => n.IsEnabled()))
        {
            var capability = services.Catalog.Find(node.GetActionId())!.Metadata.Availability;
            if (capability == FlowActionAvailability.Unimplemented)
                throw new FlowConfigurationException([new($"节点“{node.Name}”的动作不可用，请更换或停用此节点。", node.Id)]);
        }
        PointSourceCatalogue.Validate(station);
        if (station is StationTestSettings settings)
            settings.SpectralCondition?.ValidateWavelengthDifferenceRules();
        foreach (var node in station.FlowConfiguration.Nodes.Where(n => n.Kind == FlowNodeKind.Action))
            if (services.Catalog.Find(node.GetActionId())?.Metadata.PointSource is { } sourceId
                && !PointSourceCatalogue.Describe(station.GetType()).Any(s => s.Id == sourceId))
                throw new InvalidOperationException($"流程动作引用了不存在的测量来源：{sourceId}。");
    }

    public ProcessRunner<OperationRunData> CreateRunner<TStation>(TStation snapshot, object common,
        IProgress<FlowNodeRunProgress> progress, IFlowLogger logger,
        IProgress<OperationChipMeasurement> measurements, CancellationToken cancellationToken, FlowRunScope? scope = null,
        Func<OperationChipMeasurement, Task>? commit = null)
        where TStation : class, IOperationStationSettings
    {
        snapshot = ConfigurationSnapshot.Capture(snapshot);
        var (grading, qualification) = ValidateStation(snapshot, cancellationToken);
        return BuildRunner(snapshot, common, progress, logger, measurements, cancellationToken, scope,
            grading, qualification, commit, false);
    }

    /// <summary>试运行复用采集上下文，不自动判定或提交结果；显式判定节点仍按流程执行。</summary>
    public ProcessRunner<OperationRunData> CreateTrialRunner<TStation>(TStation snapshot, object common,
        IProgress<FlowNodeRunProgress> progress, IFlowLogger logger,
        IProgress<OperationChipMeasurement> measurements, CancellationToken cancellationToken, FlowRunScope? scope = null)
        where TStation : class, IOperationStationSettings
    {
        snapshot = ConfigurationSnapshot.Capture(snapshot);
        ValidateFlow(snapshot, cancellationToken);
        return BuildRunner(snapshot, common, progress, logger, measurements, cancellationToken, scope,
            null, null, null, true);
    }

    private ProcessRunner<OperationRunData> BuildRunner<TStation>(TStation snapshot, object common,
        IProgress<FlowNodeRunProgress> progress, IFlowLogger logger,
        IProgress<OperationChipMeasurement> measurements, CancellationToken cancellationToken, FlowRunScope? scope,
        GradeEvaluationPlan? grading, QualificationEvaluationPlan? qualification,
        Func<OperationChipMeasurement, Task>? commit, bool trial)
        where TStation : class, IOperationStationSettings
    {
        var plan = services.Builder.BuildPlan(snapshot.FlowConfiguration!, services.CreateAction, progress, cancellationToken, scope);
        var station = new StationDefinition(snapshot.StationName).WithSettings(snapshot)
            .Add(new ProductionGraphAction(plan, measurements, grading, qualification, commit, trial))
            .WithCompletion(plan.CreateCompletionAction());
        return new(new ProcessDefinition(station.Name).WithCommonSettings(common).Add(station), logger);
    }

    /// <summary>CSV 仍在整根 Bar 全部成功后由生产入口单独调用一次。</summary>
    public ProcessRunner<OperationRunData> CreateCsvRunner<TStation>(TStation snapshot, FlowNode node, object common,
        IProgress<FlowNodeRunProgress> progress, IFlowLogger logger, CancellationToken cancellationToken)
        where TStation : class, IOperationStationSettings
    {
        var graph = FlowConfiguration.CreateEmpty();
        var start = graph.Nodes[0]; var end = graph.Nodes[1];
        var export = node.Clone(); graph.Nodes.Insert(1, export);
        graph.Connections.Add(new() { SourceId = start.Id, TargetId = export.Id });
        graph.Connections.Add(new() { SourceId = export.Id, TargetId = end.Id });
        var plan = services.Builder.BuildPlan(graph, services.CreateAction, progress, cancellationToken);
        var station = new StationDefinition(snapshot.StationName).WithSettings(snapshot).Add(plan.Actions[export.Id]);
        return new(new ProcessDefinition(station.Name).WithCommonSettings(common).Add(station), logger);
    }

    private sealed class ProductionGraphAction(FlowExecutionPlan plan, IProgress<OperationChipMeasurement> measurements,
        GradeEvaluationPlan? grading, QualificationEvaluationPlan? qualification,
        Func<OperationChipMeasurement, Task>? commit, bool trial) : IFlowAction
    {
        public string Name => "Bar 流程";
        public async Task ExecuteAsync(IProcessContext context, CancellationToken token)
        {
            var data = context.GetData<OperationRunData>();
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
                if (grading is not null && qualification is not null)
                    data.RecordEvaluation(data.Result.EvaluateQualification(qualification), data.Result.EvaluateGrades(grading));
                var measurement = data.Capture();
                // 必须等待提交，保证结束处理及导出读取到完整结果，也限制待提交数据数量。
                if (commit is not null) await commit(measurement).ConfigureAwait(false);
                measurements.Report(measurement);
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
                var scanCount = OperationChartIdentity.ScanCount(node, data.Settings);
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
