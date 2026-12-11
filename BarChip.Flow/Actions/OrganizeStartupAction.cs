using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "组织启动", Scope = FlowActionScope.Preflight, IsCondition = true,
    Display = "放行前再次检查硬件连接，并记录启动准备结果。",
    IconGeometry = "M3,3 H15 V15 H3 Z M6,9 L8,11 12,6",
    ManualDebugBehavior = ManualDebugBehavior.AlwaysRun)]
public sealed class OrganizeStartupAction(HardwareConnectionAction hardwareConnection) : BaseAction
{
    public const string Id = "preflight.organize-startup";
    public override string Name => "组织启动";

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        // 复用只读连接检查。子调用沿用本节点上下文，因此选择的是「组织启动」的出口。
        await hardwareConnection.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
        if (context.SelectedOutput == FlowOutput.ConditionNotMet) return;

        cancellationToken.ThrowIfCancellationRequested();
        context.Log("启动准备完成，等待总流程结束后放行生产。");
    }
}
