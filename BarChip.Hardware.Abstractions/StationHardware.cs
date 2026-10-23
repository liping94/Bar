using FlowEngine;
using Instrument.Interfaces;
using Spectrometer.Interfaces;
using TcpCommunication;

namespace BarChip.Hardware.Abstractions;

[Flags]
public enum StationDeviceKinds
{
    SourceMeter = 1,
    Spectrometer = 2,
    MotionController = 4,
    Monitor = MotionController
}

/// <summary>运行快照中的设备引用；不包含连接或驱动对象。</summary>
public interface IStationHardwareBindings
{
    Guid StationId { get; }
    Guid? SourceMeterId { get; }
    Guid? SpectrometerId { get; }
    Guid? MotionControllerId => null;
    IReadOnlyList<StationDeviceBinding> DeviceBindings => StationDeviceKeys.FromLegacy(SourceMeterId, SpectrometerId, MotionControllerId);
}

public interface IStationHardware
{
    /// <summary>一次申请本 Action 需要的全部设备。未连接时失败，占用时等待；禁止嵌套申请。</summary>
    Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default);

    Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("此设备服务尚不支持按 Key 申请设备。");
}

/// <summary>仅在 using 作用域内使用设备；Dispose 释放独占权，不关闭共享连接。</summary>
public interface IStationDevicesLease : IDisposable
{
    ISourceMeter GetSourceMeter(string key) => throw new NotSupportedException("此租用未提供设备 Key。");
    ISpectrometer GetSpectrometer(string key) => throw new NotSupportedException("此租用未提供设备 Key。");
    ITcpCommunicationClient GetMotionController(string key) => throw new NotSupportedException("此租用未提供设备 Key。");
   /// <summary>
   /// 源表对象
   /// </summary>
    ISourceMeter SourceMeter { get; }
   /// <summary>
   /// 光谱仪对象
   /// </summary>
    ISpectrometer Spectrometer { get; }
    /// <summary>
    /// 运控对象
    /// </summary>
    ITcpCommunicationClient MotionController { get; }
    ITcpCommunicationClient Monitor => MotionController;
}

/// <summary>无设备服务的宿主仍可编译脚本、执行不使用设备的流程。</summary>
public sealed class UnavailableStationHardware : IStationHardware
{
    public static IStationHardware Instance { get; } = new UnavailableStationHardware();
    private UnavailableStationHardware() { }
    public Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default)
        => Task.FromException<IStationDevicesLease>(new InvalidOperationException("宿主未注册 IStationHardware 设备服务。"));
    public Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
        => Task.FromException<IStationDevicesLease>(new InvalidOperationException("宿主未注册 IStationHardware 设备服务。"));
}
