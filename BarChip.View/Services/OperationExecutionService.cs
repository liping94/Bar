using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Flow;
using BarChip.View.Conditions;
using FlowEngine;

namespace BarChip.View.Services;

/// <summary>把工位配置编排为“开始一次、逐颗 Chip 测试、正常结束一次”。不包含设备搬运规则。</summary>
public sealed class OperationExecutionService(FlowEditorServices services)
{
   public static IReadOnlyList<OperationSpectralPoint> SpectralPoints(StationCondition station)
      => (station.SpectralCondition?.ConditionItems ?? new()).Select((point, position) =>
         new OperationSpectralPoint(position, point.Index, point.Name ?? $"光谱 {position + 1}",
            (point as CustomConditionItem)?.Value ?? 0,
            point.AddFunItem?.AddMode == FuncAddMode.SpecifiedPower,
            point is SingleConditionWithIth { IthEnable: true }) { PointId = point.PointId }).ToArray();

   public void Validate(StationCondition station, CancellationToken cancellationToken = default)
   {
      if (station.FlowConfiguration is null) throw new InvalidOperationException($"{station.Info?.Description} 未配置流程。");
      var issues = services.Validator.Validate(station.FlowConfiguration, true, cancellationToken);
      if (issues.Count != 0) throw new FlowConfigurationException(issues);
      var points = SpectralPoints(station);
      if (points.Any(p => !double.IsFinite(p.Value))) throw new InvalidOperationException("光谱点数值无效。");
      var gradingErrors = ClassificationService.Validate(station);
      if (gradingErrors.Count != 0) throw new InvalidOperationException($"分档配置无效：{gradingErrors[0]}");
      var qualificationErrors = QualificationService.Validate(station);
      if (qualificationErrors.Count != 0) throw new InvalidOperationException($"合格条件无效：{qualificationErrors[0]}");
   }

   public ProcessRunner<OperationRunData> CreateRunner(StationCondition snapshot, ProcessCondition common,
      IProgress<FlowNodeRunProgress> progress, IFlowLogger logger,
      IProgress<OperationChipMeasurement> measurements, CancellationToken cancellationToken)
   {
      // Action 通过工位接口创建计划时，也必须读取本次运行自己的配置快照。
      snapshot = FlowEditorServices.CaptureSnapshot(snapshot);
      Validate(snapshot, cancellationToken);
      var grading = ClassificationService.CreatePlan(snapshot);
      var qualification = QualificationService.CreatePlan(snapshot);
      var source = services.BuildStation(snapshot, services.CreateAction, progress, cancellationToken);
      var graph = snapshot.FlowConfiguration!;
      var nodes = graph.Nodes.ToDictionary(n => n.Id);
      var next = graph.Connections.ToDictionary(e => e.SourceId, e => e.TargetId);
      var ordered = new List<FlowNode>();
      var node = graph.Nodes.Single(n => n.Kind == FlowNodeKind.Start);
      while (true)
      {
         ordered.Add(node);
         if (!next.TryGetValue(node.Id, out var id)) break;
         node = nodes[id];
      }
      var actions = ordered.Zip(source.Actions).ToArray();
      var station = new StationDefinition(source.Name).WithSettings(snapshot);
      station.Add(actions.First().Second);
      station.Add(new ChipLoopAction(actions.Where(a => a.First.Kind == FlowNodeKind.Action)
         .Select(a => (a.First, a.Second)).ToArray(), measurements, grading, qualification));
      station.Add(actions.Last().Second);
      return new ProcessRunner<OperationRunData>(new ProcessDefinition(source.Name).WithCommonSettings(common).Add(station), logger);
   }

   private sealed class ChipLoopAction((FlowNode Node, IFlowAction Action)[] actions,
      IProgress<OperationChipMeasurement> measurements, GradeEvaluationPlan grading, QualificationEvaluationPlan qualification) : IFlowAction
   {
      public string Name => "Chip 测试";
      public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
      {
         var data = context.GetData<OperationRunData>();
         for (var chip = 1; chip <= data.ChipCount; chip++)
         {
            await context.WaitIfPausedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            data.BeginChip(chip);
            foreach (var (node, action) in actions)
            {
               var id = node.GetActionId();
               for (var scan = 1; scan <= OperationChartIdentity.ScanCount(node); scan++)
               {
                  data.BeginAction(id, node.Id, scan);
                  try
                  {
                     var actionContext = new ActionContext(context, action);
                     await context.WaitIfPausedAsync(cancellationToken);
                     cancellationToken.ThrowIfCancellationRequested();
                     if (id == "builtin.osa")
                     {
                        foreach (var point in data.SpectralPoints)
                        {
                           await context.WaitIfPausedAsync(cancellationToken);
                           cancellationToken.ThrowIfCancellationRequested();
                           data.SpectralPoint = point;
                           await action.ExecuteAsync(actionContext, cancellationToken);
                           cancellationToken.ThrowIfCancellationRequested();
                           if (!data.HasCurve(data.CurrentChartKey)) throw new InvalidOperationException($"光谱点“{point.Name}”未返回测量数据。");
                        }
                        data.SpectralPoint = null;
                     }
                     else
                     {
                        await action.ExecuteAsync(actionContext, cancellationToken);
                        if (id == "builtin.liv" && !data.HasCurve(data.CurrentChartKey)) throw new InvalidOperationException("LIV 未返回测量数据。");
                     }
                  }
                  finally { data.EndAction(); }
               }
            }
            cancellationToken.ThrowIfCancellationRequested();
            data.RecordEvaluation(data.Result.EvaluateQualification(qualification), data.Result.EvaluateGrades(grading));
            measurements.Report(data.Capture());
         }
      }
   }

   private sealed class ActionContext(IProcessContext source, IFlowAction action) : IProcessContext
   {
      public ProcessDefinition Process => source.Process;
      public StationDefinition Station => source.Station;
      public IFlowAction Action => action;
      public T GetData<T>() where T : class => source.GetData<T>();
      public T GetCommonSettings<T>() where T : class => source.GetCommonSettings<T>();
      public T GetStationSettings<T>() where T : class => source.GetStationSettings<T>();
      public Task WaitIfPausedAsync(CancellationToken cancellationToken) => source.WaitIfPausedAsync(cancellationToken);
      public void Log(string message, FlowLogLevel level = FlowLogLevel.Information, Exception? exception = null)
         => source.Log(message, level, exception);
   }
}
