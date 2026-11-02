using BarChip.Flow.Configuration;
using BarChip.Common.Models;
using BarChip.Common.Serialization;
using BarChip.Flow.Runtime;
using FlowEngine;

namespace BarChip.Flow.Operation;

/// <summary>
/// 把工位配置编排为“开始一次、逐颗 Chip 测试、正常结束一次”。不包含设备搬运规则。
/// </summary>
/// <param name="services">业务服务集合。</param>
public sealed class OperationExecutionService(FlowRuntimeServices services)
{
   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   public void Validate<TStation>(TStation station, CancellationToken cancellationToken = default)
      where TStation : class, IOperationStationSettings
      => ValidateStation(station, cancellationToken);

   /// <summary>校验并冻结判定计划，避免同一次构建重复发现指标和生成规则。</summary>
   private (GradeEvaluationPlan Grading, QualificationEvaluationPlan Qualification) ValidateStation<TStation>(
      TStation station, CancellationToken cancellationToken)
      where TStation : class, IOperationStationSettings
   {
      ArgumentNullException.ThrowIfNull(station);
      if (station.FlowConfiguration is null) throw new InvalidOperationException($"{station.StationName} 未配置流程。");
      var issues = services.Validator.Validate(station.FlowConfiguration, true, cancellationToken);
      if (issues.Count != 0) throw new FlowConfigurationException(issues);
      PointSourceCatalogue.Validate(station);
      foreach (var node in station.FlowConfiguration.Nodes.Where(n => n.Kind == FlowNodeKind.Action))
         if (services.Catalog.Find(node.GetActionId())?.Metadata.PointSource is { } sourceId
             && !PointSourceCatalogue.Describe(station.GetType()).Any(s => s.Id == sourceId))
            throw new InvalidOperationException($"流程动作引用了不存在的测量来源：{sourceId}。");
      // 配置的判定计划由工位契约提供，流程层只消费已验证的业务规则。
      GradeEvaluationPlan grading;
      QualificationEvaluationPlan qualification;
      try { grading = station.CreateGradePlan(); }
      catch (InvalidOperationException ex) { throw new InvalidOperationException($"分档配置无效：{ex.Message}", ex); }
      try { qualification = station.CreateQualificationPlan(); }
      catch (InvalidOperationException ex) { throw new InvalidOperationException($"合格条件无效：{ex.Message}", ex); }
      return (grading, qualification);
   }

   /// <summary>
   /// 根据工位快照创建本次生产流程执行器。
   /// </summary>
   /// <param name="snapshot">独立的工位配置快照。</param>
   /// <param name="common">本次运行的公共配置快照。</param>
   /// <param name="progress">执行进度。</param>
   /// <param name="logger">日志记录器。</param>
   /// <param name="measurements">测量数据集合。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>本次生产运行的流程执行器。</returns>
   public ProcessRunner<OperationRunData> CreateRunner<TStation>(TStation snapshot, object common,
      IProgress<FlowNodeRunProgress> progress, IFlowLogger logger,
      IProgress<OperationChipMeasurement> measurements, CancellationToken cancellationToken)
      where TStation : class, IOperationStationSettings
   {
      // Action 通过工位接口创建计划时，也必须读取本次运行自己的配置快照。
      snapshot = ConfigurationSnapshot.Capture(snapshot);
      var (grading, qualification) = ValidateStation(snapshot, cancellationToken);
      var source = services.Builder.BuildStation(snapshot.FlowConfiguration!, snapshot.StationName,
         services.CreateAction, snapshot, progress, cancellationToken);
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
      // CSV 使用整根 Bar 的完成结果，由任务收尾执行一次，不能放进逐颗 Chip 循环。
      station.Add(new ChipLoopAction(actions.Where(a => a.First.Kind == FlowNodeKind.Action
            && a.First.GetActionId() != BarChip.Flow.Actions.CsvExportAction.Id)
         .Select(a => (a.First, a.Second, services.Catalog.Find(a.First.GetActionId())!.Metadata)).ToArray(), measurements, grading, qualification));
      station.Add(actions.Last().Second);
      return new ProcessRunner<OperationRunData>(new ProcessDefinition(source.Name).WithCommonSettings(common).Add(station), logger);
   }

   /// <summary>复用节点参数、IoC 和运行进度机制，只执行任务选中的 CSV 收尾节点。</summary>
   public ProcessRunner<OperationRunData> CreateCsvRunner<TStation>(TStation snapshot, FlowNode node, object common,
      IProgress<FlowNodeRunProgress> progress, IFlowLogger logger, CancellationToken cancellationToken)
      where TStation : class, IOperationStationSettings
   {
      var graph = FlowConfiguration.CreateEmpty();
      var start = graph.Nodes[0]; var end = graph.Nodes[1];
      var export = node.Clone();
      graph.Nodes.Insert(1, export);
      graph.Connections.Add(new() { SourceId = start.Id, TargetId = export.Id });
      graph.Connections.Add(new() { SourceId = export.Id, TargetId = end.Id });
      var source = services.Builder.BuildStation(graph, snapshot.StationName,
         services.CreateAction, snapshot, progress, cancellationToken);
      // 开始和结束处理已经在测试流程中执行过，此处只取中间的导出动作。
      var station = new StationDefinition(source.Name).WithSettings(snapshot).Add(source.Actions[1]);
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
      public string Name => "Chip 测试";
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
                           throw new InvalidOperationException($"{metadata.Name} {data.CurrentPoint?.Name} 未返回曲线数据。");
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
