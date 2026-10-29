using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Flow;
using BarChip.View.Conditions;
using FlowEngine;

namespace BarChip.View.Services;

/// <summary>
/// 把工位配置编排为“开始一次、逐颗 Chip 测试、正常结束一次”。不包含设备搬运规则。
/// </summary>
/// <param name="services">业务服务集合。</param>
public sealed class OperationExecutionService(FlowEditorServices services)
{
   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   public void Validate(StationCondition station, CancellationToken cancellationToken = default)
   {
      if (station.FlowConfiguration is null) throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("Ui0HasNoFlowConfigured", station.Info?.Description));
      var issues = services.Validator.Validate(station.FlowConfiguration, true, cancellationToken);
      if (issues.Count != 0) throw new FlowConfigurationException(issues);
      PointSourceCatalogue.Validate(station);
      foreach (var node in station.FlowConfiguration.Nodes.Where(n => n.Kind == FlowNodeKind.Action))
         if (services.Catalog.Find(node.GetActionId())?.Metadata.PointSource is { } sourceId
             && !PointSourceCatalogue.Describe(station.GetType()).Any(s => s.Id == sourceId))
            throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("UiFlowActionReferencesAMissingMeasurementSource0", sourceId));
      var gradingErrors = ClassificationService.Validate(station);
      if (gradingErrors.Count != 0) throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("UiInvalidBinningConfiguration0", gradingErrors[0]));
      var qualificationErrors = QualificationService.Validate(station);
      if (qualificationErrors.Count != 0) throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("UiInvalidPassCriteria0", qualificationErrors[0]));
   }

   /// <summary>
   /// 根据工位快照创建本次生产流程执行器。
   /// </summary>
   /// <param name="snapshot">独立的工位配置快照。</param>
   /// <param name="common">每行输出的公共字段键。</param>
   /// <param name="progress">执行进度。</param>
   /// <param name="logger">日志记录器。</param>
   /// <param name="measurements">测量数据集合。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>本次生产运行的流程执行器。</returns>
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
         .Select(a => (a.First, a.Second, services.Catalog.Find(a.First.GetActionId())!.Metadata)).ToArray(), measurements, grading, qualification));
      station.Add(actions.Last().Second);
      return new ProcessRunner<OperationRunData>(new ProcessDefinition(source.Name).WithCommonSettings(common).Add(station), logger);
   }

   /// <summary>
   /// 初始化 ChipLoopAction 实例。
   /// </summary>
   /// <param name="actions">可用动作集合。</param>
   /// <param name="measurements">测量数据集合。</param>
   /// <param name="grading">已验证的参数分档计划。</param>
   /// <param name="qualification">已验证的合格判定计划。</param>
   private sealed class ChipLoopAction((FlowNode Node, IFlowAction Action, FlowActionAttribute Metadata)[] actions,
      IProgress<OperationChipMeasurement> measurements, GradeEvaluationPlan grading, QualificationEvaluationPlan qualification) : IFlowAction
   {
      /// <summary>
      /// 名称。
      /// </summary>
      [BarChip.Language.LocalizedProperty] public string Name => BarChip.Language.LangService.Instance.GetValue("UiChipTest");
      /// <summary>
      /// 异步执行当前操作。
      /// </summary>
      /// <param name="context">执行上下文。</param>
      /// <param name="cancellationToken">用于取消操作的令牌。</param>
      /// <returns>表示异步操作完成的任务。</returns>
      public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
      {
         var data = context.GetData<OperationRunData>();
         for (var chip = 1; chip <= data.ChipCount; chip++)
         {
            await context.WaitIfPausedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            data.BeginChip(chip);
            foreach (var (node, action, metadata) in actions)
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
                     // 目录元数据同样适用于脚本包装的 Action，不依赖动作 CLR 类型或内置 Id。
                     if (metadata.PointSource is { } sourceId)
                     {
                        foreach (var point in data.PointPlan.Points(sourceId))
                        {
                           await context.WaitIfPausedAsync(cancellationToken);
                           cancellationToken.ThrowIfCancellationRequested();
                           data.CurrentPoint = point;
                           await Execute();
                        }
                     }
                     else await Execute();

                     async Task Execute()
                     {
                        await action.ExecuteAsync(actionContext, cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (metadata.RequiresCurve && !data.HasCurve(data.CurrentChartKey))
                           throw new InvalidOperationException(BarChip.Language.LangService.Instance.Format("Ui01ReturnedNoChartData", metadata.Name, data.CurrentPoint?.Name));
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

   /// <summary>
   /// 初始化 ActionContext 实例。
   /// </summary>
   /// <param name="source">数据来源。</param>
   /// <param name="action">流程动作。</param>
   private sealed class ActionContext(IProcessContext source, IFlowAction action) : IProcessContext
   {
      /// <summary>
      /// 流程定义。
      /// </summary>
      public ProcessDefinition Process => source.Process;
      /// <summary>
      /// 工位。
      /// </summary>
      public StationDefinition Station => source.Station;
      /// <summary>
      /// 流程动作。
      /// </summary>
      public IFlowAction Action => action;
      /// <summary>
      /// 获取当前流程的业务数据。
      /// </summary>
      /// <returns>转换或读取到的指定类型对象。</returns>
      public T GetData<T>() where T : class => source.GetData<T>();
      /// <summary>
      /// 获取流程级公共配置。
      /// </summary>
      /// <returns>转换或读取到的指定类型对象。</returns>
      public T GetCommonSettings<T>() where T : class => source.GetCommonSettings<T>();
      /// <summary>
      /// 获取当前工位配置。
      /// </summary>
      /// <returns>转换或读取到的指定类型对象。</returns>
      public T GetStationSettings<T>() where T : class => source.GetStationSettings<T>();
      /// <summary>
      /// 等待暂停状态解除，并响应取消请求。
      /// </summary>
      /// <param name="cancellationToken">用于取消操作的令牌。</param>
      /// <returns>表示异步操作完成的任务。</returns>
      public Task WaitIfPausedAsync(CancellationToken cancellationToken) => source.WaitIfPausedAsync(cancellationToken);
      /// <summary>
      /// 记录一条运行日志。
      /// </summary>
      /// <param name="message">提示或日志消息。</param>
      /// <param name="level">日志级别。</param>
      /// <param name="exception">本次操作的异常。</param>
      public void Log(string message, FlowLogLevel level = FlowLogLevel.Information, Exception? exception = null)
         => source.Log(message, level, exception);
   }
}
