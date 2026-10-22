using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.View.Services;

/// <summary>界面配置与无界面运行服务之间的适配层；只读取执行上下文的工位快照。</summary>
public sealed class StationHardwareService(HardwareService hardware) : IStationHardware
{
    public async Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (requiredDevices == 0 || (requiredDevices & ~(StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer | StationDeviceKinds.MotionController)) != 0)
            throw new ArgumentOutOfRangeException(nameof(requiredDevices));
        cancellationToken.ThrowIfCancellationRequested();
        await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
        var bindings = context.GetStationSettings<IStationHardwareBindings>();
        try
        {
            // 目录和初始化集合属于 UI 线程。只把不可变描述传给执行线程。
            var devices = await hardware.OnUiAsync(async () =>
            {
                await hardware.InitializeAsync();
                cancellationToken.ThrowIfCancellationRequested();
                var result = new List<HardwareDevice>();
                void Add(StationDeviceKinds kind, Guid? id)
                {
                    var title = kind switch { StationDeviceKinds.SourceMeter => "源表", StationDeviceKinds.Spectrometer => "光谱仪", _ => "运动控制" };
                    if (id is null || id == Guid.Empty) throw new InvalidOperationException($"未配置{title}。");
                    var saved = hardware.Devices.SingleOrDefault(device => device.Id == id)
                        ?? throw new InvalidOperationException($"绑定的{title}（{id}）已删除或不存在。");
                    var device = HardwareService.Describe(saved);
                    if (device.Kind != kind) throw new InvalidOperationException($"设备“{saved.Name}”（{id}）不是{title}。");
                    result.Add(device);
                }
                if (requiredDevices.HasFlag(StationDeviceKinds.SourceMeter)) Add(StationDeviceKinds.SourceMeter, bindings.SourceMeterId);
                if (requiredDevices.HasFlag(StationDeviceKinds.Spectrometer)) Add(StationDeviceKinds.Spectrometer, bindings.SpectrometerId);
                if (requiredDevices.HasFlag(StationDeviceKinds.MotionController)) Add(StationDeviceKinds.MotionController, bindings.MotionControllerId);
                return result;
            }).ConfigureAwait(false);
            var lease = await hardware.DeviceRuntime.AcquireAsync(context, devices, cancellationToken).ConfigureAwait(false);
            try
            {
                await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"工位“{context.Station.Name}”（{bindings.StationId}）获取设备失败：{ex.Message}", ex);
        }
    }
}
