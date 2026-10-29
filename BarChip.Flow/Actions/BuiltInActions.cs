using FlowEngine;

namespace BarChip.Flow.Actions;

//[FlowAction("builtin.delay", "延时", Display = "等待指定毫秒数后继续下一个步骤。等待期间支持流程停止。", Icon = "Clock")]
//public sealed class DelayAction : IFlowAction
//{
//    /// <summary>
//    /// 名称。
//    /// </summary>
//    public string Name => "延时";
//    /// <summary>
//    /// 等待时间 (ms)。
//    /// </summary>
//    [FlowParameter("等待时间 (ms)", Description = "0 至 600000 毫秒。", DefaultValue = 100, Minimum = 0, Maximum = 600000)]
//    public int Milliseconds { get; set; } = 100;
//    /// <summary>
//    /// 异步执行当前操作。
//    /// </summary>
//    /// <param name="context">执行上下文。</param>
//    /// <param name="cancellationToken">用于取消操作的令牌。</param>
//    /// <returns>表示异步操作完成的任务。</returns>
//    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken) => Task.Delay(Milliseconds, cancellationToken);
//}

//[FlowAction("builtin.log", "写日志", Display = "将消息写入当前流程日志。可改用 C# 脚本，通过 Context.Log(...) 记录信息，通过 Parameters[\"Message\"] 读取节点参数。", Icon = "Log", SupportsScript = true)]
//public sealed class LogAction : IFlowAction
//{
//    /// <summary>
//    /// 名称。
//    /// </summary>
//    public string Name => "写日志";
//    /// <summary>
//    /// 消息。
//    /// </summary>
//    [FlowParameter("消息", Description = "记录到流程日志的文本。", DefaultValue = "步骤执行完成", Order = 0)]
//    public string Message { get; set; } = "步骤执行完成";
//    /// <summary>
//    /// 日志级别。
//    /// </summary>
//    [FlowParameter("日志级别", DefaultValue = FlowLogLevel.Information, Order = 1)]
//    public FlowLogLevel Level { get; set; } = FlowLogLevel.Information;
//    /// <summary>
//    /// 异步执行当前操作。
//    /// </summary>
//    /// <param name="context">执行上下文。</param>
//    /// <param name="cancellationToken">用于取消操作的令牌。</param>
//    /// <returns>表示异步操作完成的任务。</returns>
//    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
//    {
//        cancellationToken.ThrowIfCancellationRequested();
//        context.Log(Message, Level);
//        return Task.CompletedTask;
//    }
//}
