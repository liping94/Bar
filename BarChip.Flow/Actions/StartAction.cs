using BarChip.Flow.Metadata;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "开始", Scope = FlowActionScope.Shared, Display = "流程开始时执行初始化和准备处理。", SupportsScript = true, IconGeometry = FlowActionIcon.StartGeometry, ManualDebugBehavior = ManualDebugBehavior.AlwaysRun)]
public sealed class StartAction : BaseAction
{
    public const string Id = "builtin.start";
    /// <summary>
    /// 名称。
    /// </summary>
    public override string Name => "开始";

    /// <summary>
    /// 提供开始节点的业务扩展入口，当前不执行设备操作。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // 本 Action 声明为 FlowActionScope.Shared，既可能运行在「工位流程」也可能运行在「总流程预检」：
        // - 工位流程：context.GetData<object>() 为 OperationRunData（可通过 context.GetStationSettings<IStationRuntimeSettings>() 读当前工位）
        // - 预检总流程：context.GetData<object>() 为 ProductionPreflightData（Stations 包含本次参与预检的所有工位）
        // 需要设备服务时可通过构造函数注入 IStationHardware，与其他 Action 一致。
        return Task.CompletedTask;
    }
}
