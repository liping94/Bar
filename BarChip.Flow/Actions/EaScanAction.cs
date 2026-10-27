using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.ea", "Ea测试", Display = "EA芯片加电测试", SupportsScript = true, Icon = "Ea")]

public class EaScanAction : IFlowAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name => "Ea芯片加电测试";

   /// <summary>
   /// 是否启用。
   /// </summary>
   [FlowParameter("是否启用",DefaultValue = true,Required = true)]
   public bool IsEnable { get; set; }

   /// <summary>
   /// 保留 EA 动作的执行入口，当前未实现采集逻辑。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      return Task.CompletedTask;
   }
}