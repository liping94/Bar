using BarChip.Flow.Runtime;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "发送信号", Display = "选择目标工位等待节点声明的信号，发送一次许可。", Icon = "Signal", ManualDebugBehavior = ManualDebugBehavior.Skip)]
public sealed class PublishSignalAction : IFlowAction
{
    public const string Id = "builtin.publish-signal";
    public string Name => "发送信号";

    [FlowParameter("目标信号", Required = true, OptionsSource = "flow.signals")]
    public string Target { get; set; } = "";

    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var scope = FlowRunScope.From(context);
        scope.Session.Publish(scope, FlowSignalAddress.Parse(Target));
        context.Log($"已发送信号：{scope.Session.DisplayName(FlowSignalAddress.Parse(Target))}。");
        return Task.CompletedTask;
    }
}
