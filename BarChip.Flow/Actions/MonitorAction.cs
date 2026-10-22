using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.monitor", "运控", Display = "运控", SupportsScript = true, Icon = "Monitor")]
public class MonitorAction : IFlowAction
{
   public string Name => "运控";

   [FlowParameter("指令", DefaultValue = "", Description = "运控指令", Order = 1, Required = true)]
   public int? ActionTimes { get; set; } = 1;
   public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      return Task.CompletedTask;
   }
}