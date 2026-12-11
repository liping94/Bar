using BarChip.Flow.Preflight;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(Id, "硬件连接", Scope = FlowActionScope.Preflight, IsCondition = true, SupportsScript = true,
    Display = "检查本次参与工位的已配置设备是否连接。",
    IconGeometry = "M4,7 H14 V13 H4 Z M1,10 H4 M14,10 H17 M7,7 V3 M11,7 V3 M7,13 V17 M11,13 V17",
    ManualDebugBehavior = ManualDebugBehavior.AlwaysRun)]
public sealed class HardwareConnectionAction(IPreflightDevices devices) : BaseAction
{
    public const string Id = "preflight.hardware-connection";
    public override string Name => "硬件连接";

    public override Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        var data = context.GetData<ProductionPreflightData>();
        foreach (var station in data.Stations)
        {
            foreach (var device in station.DeviceBindings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (device.DeviceId != Guid.Empty && devices.IsConnected(device.DeviceId)) continue;
                var name = string.IsNullOrWhiteSpace(device.Alias) ? device.Key : device.Alias;
                data.Reject(context, $"工位“{station.StationName}”的设备“{name}”未连接。");
                return Task.CompletedTask;
            }
        }
        context.Log("参与工位的已配置设备均已连接。");
        return Task.CompletedTask;
    }
}
