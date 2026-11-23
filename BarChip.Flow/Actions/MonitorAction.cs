using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.monitor", "运控", Display = "运控", SupportsScript = true, Icon = "Monitor", Availability = FlowActionAvailability.Unimplemented)]
public class MonitorAction : BaseAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "运控";

   /// <summary>
   /// 指令。
   /// </summary>
   [FlowParameter("指令", DefaultValue = "", Description = "运控指令", Order = 1, Required = true)]
   public string? Command { get; set; } 
   /// <summary>
   /// 异步执行当前操作。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      return Task.CompletedTask;
   }
}