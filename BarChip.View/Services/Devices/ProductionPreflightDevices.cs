using BarChip.Flow.Preflight;
using BarChip.Hardware;

namespace BarChip.View.Services.Devices;

/// <summary>把预检连接到当前硬件会话和工位温控器。</summary>
public sealed class ProductionPreflightDevices(HardwareService hardware, TemperatureCalibrationService temperature) : IPreflightDevices
{
    public bool IsConnected(Guid deviceId)
        => hardware.DeviceRuntime.GetConnectionState(deviceId) == HardwareConnectionState.Connected;

    public async Task<double?> ReadTemperatureAsync(Guid stationId, CancellationToken cancellationToken)
    {
        var controller = temperature.GetController(stationId);
        if (controller?.IsConnected != true) return null;
        var reading = await controller.ReadAsync(cancellationToken).ConfigureAwait(false);
        // 绑定位在读取期间变更时，丢弃旧控制器的读数。
        return ReferenceEquals(temperature.GetController(stationId), controller) && controller.IsConnected
            ? reading.Temperature : null;
    }
}
