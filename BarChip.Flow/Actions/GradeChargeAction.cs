using BarChip.Common.Models;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>
/// 根据当前工位配置，对当前 Chip 的测试结果执行合格性判定和参数分档，并记录判定明细。
/// </summary>
[FlowAction("builtin.grade", "合格判定与分档", Display = "对测试结果进行合格性判断与分档操作", Icon = "GradeCharge", SupportsScript = true)]
public class GradeChargeAction : BaseAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "合格判定与分档";
   /// <summary>
   /// 使用工位的判定计划计算合格性与分档，并写入当前 Chip 的运行数据。
   /// </summary>
   /// <param name="context">提供当前 <see cref="OperationRunData" /> 的流程上下文。</param>
   /// <param name="cancellationToken">流程取消令牌，在开始判定前及写入结果前检查。</param>
   /// <returns>判定、记录和日志写入完成后返回的已完成任务；本方法同步执行上述操作。</returns>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      await context.WaitIfPausedAsync(cancellationToken);
      var data = context.GetData<OperationRunData>();
      data.EvaluateResult(cancellationToken);
      var qualification = data.Qualification!;
      // 筛选未通过条件项标识
      var ngItems = qualification.Items?.Where(p => p is
      { Status: not QualificationStatus.Passed and not QualificationStatus.NotConfigured }).Select(p => p.DisplayName);
      data.Result.Passed = qualification.IsQualified;
      context.Log($"合格判定：{qualification.Status}，{qualification.Items.Count} 个判断项； Ng信息为:{string.Join("|", [.. ngItems!])}; 分档：{data.Grades.Count} 个判断项。");
   }
}
