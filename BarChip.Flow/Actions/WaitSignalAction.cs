using BarChip.Flow.Runtime;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "等待信号", Display = "声明本工位的信号名称。每次等待领取一次许可，0 毫秒表示无限等待。", Icon = "Wait", ManualDebugBehavior = ManualDebugBehavior.Skip)]
public sealed class WaitSignalAction : IFlowAction
{
    public const string Id = "builtin.wait-signal";
    public string Name => "等待信号";

    [FlowParameter("信号名称", Required = true, Order = 1)]
    public string SignalName { get; set; } = "";

    [FlowParameter("初始允许一次", DefaultValue = false, Order = 2)]
    public bool InitialPermit { get; set; }

    [FlowParameter("超时（毫秒）", DefaultValue = 0, Minimum = 0, Maximum = int.MaxValue, Order = 3)]
    public int TimeoutMilliseconds { get; set; }

    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        var scope = FlowRunScope.From(context);
        var address = new FlowSignalAddress(scope.StationId, SignalName.Trim());
        context.Log($"等待信号：{SignalName}。");
        if (context is FlowNodeExecutionContext node) node.ReportWaiting(SignalName);
        await scope.Session.WaitAsync(scope, address, TimeoutMilliseconds, cancellationToken).ConfigureAwait(false);
        // 暂停时可保留收到的许可，恢复后才能继续后续设备操作。
        await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        context.Log($"已领取信号：{SignalName}。");
    }
}
