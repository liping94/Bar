using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("example.dual-source", "双源表设备访问示例", Display = "按 smu1、smu2 获取两台源表；仅演示访问，不执行扫描。", SupportsScript = true, Icon = "Liv")]
public sealed class DualSourceAccessAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "双源表设备访问示例";

    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var devices = await hardware.AcquireAsync(context, new[]
        {
            new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"),
            new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu2")
        }, cancellationToken);
        var meter1 = devices.GetSourceMeter("smu1");
        var meter2 = devices.GetSourceMeter("smu2");
        context.Log($"已取得整台源表 smu1（{meter1.GetType().Name}）和 smu2（{meter2.GetType().Name}），未发送测量指令。");
    }
}
