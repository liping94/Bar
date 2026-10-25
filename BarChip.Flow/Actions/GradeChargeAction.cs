using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.grade","合格判定与分档",Display = "对测试结果进行合格性判断与分档操作",Icon = "GradeCharge",SupportsScript = true)]
public class GradeChargeAction : IFlowAction
{
   public string Name => "合格判定与分档";
   public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      throw new NotImplementedException();
   }
}