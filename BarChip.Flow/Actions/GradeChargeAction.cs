using BarChip.Flow.Operation;
using FlowEngine;
using BarChip.Common.Models;

namespace BarChip.Flow.Actions;

/// <summary>
/// 根据当前工位配置，对当前 Chip 的测试结果执行合格性判定和参数分档，并记录判定明细。
/// </summary>
[FlowAction("builtin.grade","合格判定与分档",Display = "对测试结果进行合格性判断与分档操作",Icon = "GradeCharge",SupportsScript = true)]
public class GradeChargeAction : BaseAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "合格判定与分档";
   /// <summary>
   /// 创建当前配置的判定计划，计算合格性与分档结果，并写入当前 Chip 的运行数据。
   /// </summary>
   /// <param name="context">流程上下文，必须提供 <see cref="OperationRunData" /> 业务数据及实现 <see cref="IResultEvaluationSettings" /> 的工位配置。</param>
   /// <param name="cancellationToken">流程取消令牌，在开始判定前及写入结果前检查。</param>
   /// <returns>判定、记录和日志写入完成后返回的已完成任务；本方法同步执行上述操作。</returns>
   public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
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
