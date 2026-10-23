using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.View.Services;

/// <summary>界面配置与无界面运行服务之间的适配层；只读取执行上下文的工位快照。</summary>
public sealed class StationHardwareService(HardwareService hardware) : IStationHardware
{
    public Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (requiredDevices == 0 || (requiredDevices & ~(StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer | StationDeviceKinds.MotionController)) != 0)
            throw new ArgumentOutOfRangeException(nameof(requiredDevices));
        var bindings = context.GetStationSettings<IStationHardwareBindings>();
        var requests = new List<StationDeviceRequest>();
        foreach (var kind in new[] { StationDeviceKinds.SourceMeter, StationDeviceKinds.Spectrometer, StationDeviceKinds.MotionController })
        {
            if (!requiredDevices.HasFlag(kind)) continue;
            var matches = bindings.DeviceBindings.Where(b => b.Kind == kind).ToArray();
            if (matches.Length == 0)
                throw new InvalidOperationException($"工位“{context.Station.Name}”未配置{DeviceTitle(kind)}。");
            if (matches.Length != 1)
                throw new InvalidOperationException($"工位“{context.Station.Name}”的{DeviceTitle(kind)}配置数量为 {matches.Length}，请按 Key 申请；不能自动选择第一台。");
            requests.Add(new(kind, matches[0].Key));
        }
        return AcquireAsync(context, requests, cancellationToken);
    }

    public async Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requests);
        cancellationToken.ThrowIfCancellationRequested();
        await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
        var bindings = context.GetStationSettings<IStationHardwareBindings>();
        try
        {
            var configured = bindings.DeviceBindings.ToArray();
            StationDeviceKeys.Validate(configured);
            if (requests.Count == 0) throw new ArgumentException("请至少申请一个设备 Key。");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var resolved = requests.Select(request =>
            {
                if (request is null || !StationDeviceKeys.IsDeviceKind(request.Kind)) throw new ArgumentException("设备请求类型无效。");
                var key = StationDeviceKeys.Normalize(request.Key);
                if (!keys.Add(key)) throw new ArgumentException($"重复申请设备 Key“{key}”。");
                var binding = configured.SingleOrDefault(b => StationDeviceKeys.Normalize(b.Key) == key)
                    ?? throw new InvalidOperationException($"未配置设备 Key“{key}”。");
                if (binding.Kind != request.Kind) throw new InvalidOperationException($"设备 Key“{key}”不是{DeviceTitle(request.Kind)}。");
                return binding with { Key = key };
            }).ToArray();
            var descriptions = new List<string>();
            // 目录和初始化集合属于 UI 线程。只把不可变描述传给执行线程。
            var devices = await hardware.OnUiAsync(async () =>
            {
                await hardware.InitializeAsync();
                cancellationToken.ThrowIfCancellationRequested();
                var result = new Dictionary<string, HardwareDevice>(StringComparer.Ordinal);
                foreach (var binding in resolved)
                {
                    var saved = hardware.Devices.SingleOrDefault(device => device.Id == binding.DeviceId)
                        ?? throw new InvalidOperationException($"Key“{binding.Key}”的设备（{binding.DeviceId}）已删除或不存在。");
                    var device = HardwareService.Describe(saved);
                    if (device.Kind != binding.Kind) throw new InvalidOperationException($"Key“{binding.Key}”的实际设备不是{DeviceTitle(binding.Kind)}。");
                    result.Add(binding.Key, device);
                    descriptions.Add($"设备 Key“{binding.Key}” → {saved.Name} · {saved.Model} · {saved.Endpoint}");
                }
                return result;
            }).ConfigureAwait(false);
            var lease = await hardware.DeviceRuntime.AcquireAsync(context, devices, cancellationToken).ConfigureAwait(false);
            try
            {
                await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var description in descriptions) context.Log(description);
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

    private static string DeviceTitle(StationDeviceKinds kind) => kind switch
    {
        StationDeviceKinds.SourceMeter => "源表",
        StationDeviceKinds.Spectrometer => "光谱仪",
        StationDeviceKinds.MotionController => "运动控制器",
        _ => kind.ToString()
    };
}
