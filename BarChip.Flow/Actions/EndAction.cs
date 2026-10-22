using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "结束", Display = "流程正常走到结束节点时执行结果整理等收尾处理。", SupportsScript = true, IconGeometry = "M3,3 H15 V15 H3 Z")]
public sealed class EndAction : IFlowAction
{
    public const string Id = "builtin.end";
    public string Name => "结束";

    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // 在这里编写结束处理，例如汇总结果、保存本次测试数据。
        // 前序步骤失败或手动停止时不会执行这里；设备释放应放在其使用处的 using / finally 中。
        return Task.CompletedTask;
    }
}
