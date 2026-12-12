using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using Instrument.Interfaces;

namespace BarChip.View.Services.Operation;

/// <summary>同一工位运行快照的参数与设备访问入口。</summary>
public sealed class OperationRuntimeSession
{
    private readonly IStationHardware _hardware;
    private readonly OperationRuntimeSnapshot _snapshot;

    internal OperationRuntimeSession(OperationRuntimeSnapshot snapshot, OperationRunData? run,
        IStationHardware hardware)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        Run = run;
        _hardware = hardware ?? throw new ArgumentNullException(nameof(hardware));
    }

    public ITestPlanSettings Plan => _snapshot.Plan;
    public MachineTestSettings Machine => _snapshot.Machine;
    public IOperationStationSettings Station => _snapshot.Station;
    public StationTestSettings Settings => _snapshot.Settings;
    public OperationRunData? Run { get; }

    /// <summary>在设备租约作用域内执行操作，完成或失败后自动归还设备。</summary>
    public async Task<TResult> WithDevicesAsync<TResult>(
        IReadOnlyCollection<StationDeviceRequest> requests,
        Func<IStationDevicesLease, CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(operation);

        var lease = await _hardware.AcquireAsync(Station, this, requests, cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await operation(lease, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lease.Dispose();
        }
    }

    /// <summary>在设备租约作用域内执行操作，完成或失败后自动归还设备。</summary>
    public Task WithDevicesAsync(IReadOnlyCollection<StationDeviceRequest> requests,
        Func<IStationDevicesLease, CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return WithDevicesAsync<object?>(requests, async (lease, token) =>
        {
            await operation(lease, token).ConfigureAwait(false);
            return null;
        }, cancellationToken);
    }

    /// <summary>按工位源表用途取得物理通道，并在回调结束后归还源表。</summary>
    public Task<TResult> WithSourceChannelAsync<TResult>(StationSourceRole role,
        Func<ISmuChannel, CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var source = Station.FindSource(role)
            ?? throw new InvalidOperationException($"工位“{Station.StationName}”未配置 {role} 源表和通道。");
        var key = source.Binding.Key;
        return WithDevicesAsync([new StationDeviceRequest(StationDeviceKinds.SourceMeter, key)],
            (lease, token) => operation(lease.GetSourceMeter(key).Channel(source.Channel), token), cancellationToken);
    }

    /// <summary>按工位源表用途执行操作，并在回调结束后归还源表。</summary>
    public Task WithSourceChannelAsync(StationSourceRole role,
        Func<ISmuChannel, CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return WithSourceChannelAsync<object?>(role, async (channel, token) =>
        {
            await operation(channel, token).ConfigureAwait(false);
            return null;
        }, cancellationToken);
    }
}
