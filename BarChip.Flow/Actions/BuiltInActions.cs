using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.delay", "延时", Display = "等待指定毫秒数后继续下一个步骤。等待期间支持流程停止。", Icon = "Clock")]
public sealed class DelayAction : IFlowAction
{
    public string Name => "延时";
    [FlowParameter("等待时间 (ms)", Description = "0 至 600000 毫秒。", DefaultValue = 100, Minimum = 0, Maximum = 600000)]
    public int Milliseconds { get; set; } = 100;
    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken) => Task.Delay(Milliseconds, cancellationToken);
}

[FlowAction("builtin.log", "写日志", Display = "将消息写入当前流程日志。可改用 C# 脚本，通过 Context.Log(...) 记录信息，通过 Parameters[\"Message\"] 读取节点参数。", Icon = "Log", SupportsScript = true)]
public sealed class LogAction : IFlowAction
{
    public string Name => "写日志";
    [FlowParameter("消息", Description = "记录到流程日志的文本。", DefaultValue = "步骤执行完成", Order = 0)]
    public string Message { get; set; } = "步骤执行完成";
    [FlowParameter("日志级别", DefaultValue = FlowLogLevel.Information, Order = 1)]
    public FlowLogLevel Level { get; set; } = FlowLogLevel.Information;
    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        context.Log(Message, Level);
        return Task.CompletedTask;
    }
}
