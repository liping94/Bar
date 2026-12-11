using BarChip.Flow.Metadata;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "结束", Scope = FlowActionScope.Shared, Display = "流程正常走到结束节点时执行结果整理等收尾处理。", SupportsScript = true, IconGeometry = FlowActionIcon.EndGeometry, ManualDebugBehavior = ManualDebugBehavior.AlwaysRun)]
public sealed class EndAction : BaseAction
{
    public const string Id = "builtin.end";
    /// <summary>
    /// 名称。
    /// </summary>
    public override string Name => "结束";

    /// <summary>
    /// 提供结束节点的业务扩展入口，当前不执行设备操作。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // 本 Action 声明为 FlowActionScope.Shared：
        // - 工位流程：可检查 context.LastError 判断是否来自异常路线，并通过 OperationRunData 汇总/清理本工位收尾工作。
        // - 预检总流程：可检查 ProductionPreflightData 确认本次预检收尾状态。
        // 前序步骤失败（未接异常出口）或手动停止时不会执行这里；设备释放应放在其使用处的 using / finally 中。
        return Task.CompletedTask;
    }
}
