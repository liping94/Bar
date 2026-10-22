using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "开始", Display = "流程开始时执行初始化和准备处理。", SupportsScript = true, IconGeometry = "M4,2 L16,9 4,16 Z")]
public sealed class StartAction : IFlowAction
{
    public const string Id = "builtin.start";
    public string Name => "开始";

    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // 在这里编写开始处理，例如初始化本次测试数据、准备工位。
        // 需要设备服务时可通过构造函数注入 IStationHardware，与其他 Action 一致。
        return Task.CompletedTask;
    }
}
