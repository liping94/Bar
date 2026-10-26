using FlowEngine;
using BarChip.Common.Models;

namespace BarChip.Flow.Actions;

/// <summary>
/// 根据当前工位配置，对当前 Chip 的测试结果执行合格性判定和参数分档，并记录判定明细。
/// </summary>
/// <remarks>
/// 应在开始当前 Chip 且所需测量属性已赋值后执行。合格性结果参与 Chip 结论合并，分档结果仅作为明细保存。
/// </remarks>
[FlowAction("builtin.grade","合格判定与分档",Display = "对测试结果进行合格性判断与分档操作",Icon = "GradeCharge",SupportsScript = true)]
public class GradeChargeAction : IFlowAction
{
   /// <inheritdoc />
   public string Name => "合格判定与分档";
   /// <summary>
   /// 创建当前配置的判定计划，计算合格性与分档结果，并写入当前 Chip 的运行数据。
   /// </summary>
   /// <param name="context">
   /// 流程上下文，必须提供 <see cref="OperationRunData"/> 业务数据及实现
   /// <see cref="IResultEvaluationSettings"/> 的工位配置。
   /// </param>
   /// <param name="cancellationToken">流程取消令牌，在开始判定前及写入结果前检查。</param>
   /// <returns>判定、记录和日志写入完成后返回的已完成任务；本方法同步执行上述操作。</returns>
   /// <remarks>
   /// 每次执行均创建新计划。配置错误通过异常报告；缺测、越界和档位冲突通过相应判定状态报告。
   /// 记录结果时，无合格规则不改变现有结论，已有的不合格结论不会被后续合格结果覆盖。
   /// 方法不执行文件或数据库持久化；实际记录行为由 <see cref="OperationRunData.RecordEvaluation"/> 完成。
   /// </remarks>
   /// <exception cref="OperationCanceledException">检查取消令牌时已收到取消请求。</exception>
   /// <exception cref="InvalidOperationException">
   /// 业务数据或工位配置缺失、类型不匹配，判定配置验证失败，或者尚未开始当前 Chip。
   /// </exception>
   /// <exception cref="System.IO.InvalidDataException">工位配置规范化时发现无效结构或重复点位标识。</exception>
   public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var data = context.GetData<OperationRunData>();
      var settings = context.GetStationSettings<IResultEvaluationSettings>();
      var qualification = data.Result.EvaluateQualification(settings);
      var grades = data.Result.EvaluateGrades(settings);
      cancellationToken.ThrowIfCancellationRequested();
      data.RecordEvaluation(qualification, grades);
      context.Log($"合格判定：{qualification.Status}，{qualification.Items.Count} 个判断项；分档：{grades.Count} 个判断项。");
      return Task.CompletedTask;
   }
}
