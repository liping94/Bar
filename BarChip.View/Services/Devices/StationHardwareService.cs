using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Runtime;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using BarChip.View.Models;

namespace BarChip.View.Services.Devices;

/// <summary>
/// 界面配置与无界面运行服务之间的适配层；只读取执行上下文的工位快照。
/// </summary>
/// <param name="hardware">硬件访问服务。</param>
public sealed class StationHardwareService(HardwareService hardware) : IStationHardware
{
    /// <summary>
    /// 按工位绑定独占申请本次执行所需的设备。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="requiredDevices">本次执行要求的设备种类。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    public Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var kinds = Enum.GetValues<StationDeviceKinds>();
        var knownKinds = kinds.Aggregate((mask, kind) => mask | kind);
        if (requiredDevices == 0 || (requiredDevices & ~knownKinds) != 0)
            throw new ArgumentOutOfRangeException(nameof(requiredDevices));
        var bindings = context.GetStationSettings<IStationHardwareBindings>();
        var requests = new List<StationDeviceRequest>();
        foreach (var kind in kinds)
        {
            if (!requiredDevices.HasFlag(kind)) continue;
            var matches = bindings.DeviceBindings.Where(b => b.Kind == kind).ToArray();
            if (matches.Length == 0)
                throw new InvalidOperationException(Language.LangService.Instance.Format("UiStation0HasNo1Configured", context.Station.Name, DeviceTitle(kind)));
            if (matches.Length != 1)
                throw new InvalidOperationException(Language.LangService.Instance.Format("UiStation0Has2DevicesOfType1Request", context.Station.Name, DeviceTitle(kind), matches.Length));
            requests.Add(new(kind, matches[0].Key));
        }
        return AcquireAsync(context, requests, cancellationToken);
    }

    /// <summary>
    /// 按工位绑定独占申请本次执行所需的设备。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="requests">本次需要申请的设备集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    public async Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var bindings = context.GetStationSettings<IStationHardwareBindings>();
        return await AcquireCoreAsync(bindings, context, context.Station.Name, context, requests, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>按冻结工位绑定申请设备，供 ViewModel 和应用内 Service 使用。</summary>
    public Task<IStationDevicesLease> AcquireAsync(IStationHardwareBindings station, object owner,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(station);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(requests);
        var stationName = station is IStationRuntimeSettings runtime ? runtime.StationName : station.StationId.ToString();
        return AcquireCoreAsync(station, owner, stationName, null, requests, cancellationToken);
    }

    private async Task<IStationDevicesLease> AcquireCoreAsync(IStationHardwareBindings bindings, object owner,
        string stationName, IProcessContext? context, IReadOnlyCollection<StationDeviceRequest> requests,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var rangeRequests = requests.ToArray().Select(r => r is null ? null : r with
        {
            Ranges = r.Ranges?.ToArray()
                ?? throw new ArgumentException(Language.LangService.Instance.GetValue("UiRangeRequestCannotBeNull"))
        }).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        if (context is not null) await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var configured = bindings.DeviceBindings.ToArray();
            StationDeviceKeys.Validate(configured);
            if (requests.Count == 0) throw new ArgumentException(Language.LangService.Instance.GetValue("UiRequestAtLeastOneDeviceKey"));
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var resolved = rangeRequests.Select(request =>
            {
                if (request is null || !StationDeviceKeys.IsDeviceKind(request.Kind)) throw new ArgumentException(Language.LangService.Instance.GetValue("UiInvalidDeviceRequestType"));
                var key = StationDeviceKeys.Normalize(request.Key);
                if (!keys.Add(key)) throw new ArgumentException(Language.LangService.Instance.Format("UiDuplicateDeviceKeyRequest0", key));
                var binding = configured.SingleOrDefault(b => StationDeviceKeys.Normalize(b.Key) == key)
                    ?? throw new InvalidOperationException(Language.LangService.Instance.Format("UiDeviceKey0IsNotConfigured", key));
                if (binding.Kind != request.Kind) throw new InvalidOperationException(Language.LangService.Instance.Format("UiDeviceKey0IsNot1", key, DeviceTitle(request.Kind)));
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
                    var saved = hardware.StationDevices.SingleOrDefault(device => device.Id == binding.DeviceId)
                        ?? throw new InvalidOperationException(Language.LangService.Instance.Format("UiTheDevice1ForKey0WasDeletedOr", binding.Key, binding.DeviceId));
                    var device = HardwareService.Describe(saved);
                    if (device.Kind != binding.Kind) throw new InvalidOperationException(Language.LangService.Instance.Format("UiThePhysicalDeviceForKey0IsNot1", binding.Key, DeviceTitle(binding.Kind)));
                    var rangeList = rangeRequests.Single(r => StationDeviceKeys.Normalize(r!.Key) == binding.Key)!.Ranges;
                    if (rangeList.Select(r=>r.Role).Distinct().Count()!=rangeList.Count) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiDuplicateRangeRoleForTheSameDevice"));
                    foreach (var range in rangeList)
                    {
                        if (binding.Kind != StationDeviceKinds.SourceMeter) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiOnlySourceMetersSupportRangeRequests"));
                        if (string.IsNullOrWhiteSpace(range.RangeId) || string.IsNullOrWhiteSpace(range.ModelId)) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiThePreviousRangeHasNoModelAssignedSelectAgain"));
                        var selection = new InstrumentRange((double)range.Value, range.UnitCode)
                        { ExactValue=range.Value,ModelId=range.ModelId,RangeId=range.RangeId,CapabilityVersion=range.CapabilityVersion,DeviceKey=binding.Key };
                        var error = SourceRangeSelections.Validate(saved,binding.Key,range.Role,selection,requireVerified:true);
                        if(error.Length>0)throw new InvalidOperationException(error);
                    }
                    result.Add(binding.Key, device);
                    descriptions.Add(Language.LangService.Instance.Format("UiDeviceKey0123", binding.Key, device.Name, saved.Model, saved.Endpoint));
                }
                return result;
            }).ConfigureAwait(false);
            var deviceLogger = Serilog.Log.ForContext("StationId", bindings.StationId)
                .ForContext("NodeId", (context as Flow.Runtime.FlowNodeExecutionContext)?.NodeId);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var device in devices)
                deviceLogger.Information("申请设备 {DeviceId} 绑定 {DeviceKey}", device.Value.Id, device.Key);
            var lease = await hardware.DeviceRuntime.AcquireAsync(owner, devices, cancellationToken).ConfigureAwait(false);
            try
            {
                if (context is not null) await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var device in devices)
                    deviceLogger.Information("已取得设备 {DeviceId} 绑定 {DeviceKey} 等待 {ElapsedMs} ms", device.Value.Id, device.Key, watch.Elapsed.TotalMilliseconds);
                if (context is not null)
                    foreach (var description in descriptions) context.Log(description);
                return lease;
            }
            catch { lease.Dispose(); throw; }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException(Language.LangService.Instance.Format("UiStation01FailedToAcquireDevice2", stationName, bindings.StationId, Language.LangService.Instance.TranslateMessage(ex.Message)), ex);
        }
    }

    /// <summary>
    /// 生成设备的显示名称。
    /// </summary>
    /// <param name="kind">种类。</param>
    /// <returns>设备的可读显示名称。</returns>
    private static string DeviceTitle(StationDeviceKinds kind) => kind.ToHardwareKind().Title();
}
