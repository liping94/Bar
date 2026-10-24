using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.ea", "Ea测试", Display = "EA芯片加电测试", SupportsScript = true, Icon = "Ea")]

public class EaScanAction : IFlowAction
{
   public string Name => "Ea芯片加电测试";
   public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      return Task.CompletedTask;
   }
}