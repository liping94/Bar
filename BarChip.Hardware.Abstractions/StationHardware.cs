using BarChip.Switches.Interfaces;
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
    OpticalSwitch = 8,
    ElectricalSwitch = 16,
    /// <summary>支持直流测量或外部触发采集的数字万用表。</summary>
    DigitalMultimeter = 32
}

/// <summary>
/// 运行快照中的设备引用；不包含连接或驱动对象。
/// </summary>
public interface IStationHardwareBindings
{
    /// <summary>
    /// 工位的稳定标识。
    /// </summary>
    Guid StationId { get; }
    /// <summary>
    /// 工位中的设备绑定集合。
    /// </summary>
    IReadOnlyList<StationDeviceBinding> DeviceBindings { get; }
    IReadOnlyList<StationSourceAssignment> SourceAssignments { get; }
}

public interface IStationHardware
{
    /// <summary>
    /// 一次申请本 Action 需要的全部设备。未连接时失败，占用时等待；禁止嵌套申请。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="requiredDevices">本次执行要求的设备种类。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按工位绑定独占申请本次执行所需的设备。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="requests">本次需要申请的设备集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default);

    /// <summary>
    /// 使用工位运行快照在 Action 外申请设备；调用方应为一次操作提供独立 owner，并释放返回的租约。
    /// </summary>
    Task<IStationDevicesLease> AcquireAsync(IStationHardwareBindings station, object owner,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default);
}

/// <summary>
/// 仅在 using 作用域内使用设备；Dispose 释放独占权，不关闭共享连接。
/// </summary>
public interface IStationDevicesLease : IDisposable
{
    /// <summary>
    /// 获取源表接口。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>已申请设备对应的源表接口。</returns>
    ISourceMeter GetSourceMeter(string key);
    /// <summary>
    /// 获取光谱仪接口。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>已申请设备对应的光谱仪接口。</returns>
    ISpectrometer GetSpectrometer(string key);
    /// <summary>
    /// 获取运动控制器接口。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>运动控制通信客户端。</returns>
    ITcpCommunicationClient GetMotionController(string key);

    /// <summary>获取已按指定 Key 申请的光开关。</summary>
    IOpticalSwitch GetOpticalSwitch(string key);

    /// <summary>获取已按指定 Key 申请的电开关。</summary>
    IElectricalSwitch GetElectricalSwitch(string key);

    /// <summary>获取已按指定 Key 申请的数字万用表。</summary>
    IDigitalMultimeter GetDigitalMultimeter(string key);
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
}

/// <summary>
/// 无设备服务的宿主仍可编译脚本、执行不使用设备的流程。
/// </summary>
public sealed class UnavailableStationHardware : IStationHardware
{
    /// <summary>
    /// 共享实例。
    /// </summary>
    public static IStationHardware Instance { get; } = new UnavailableStationHardware();
    /// <summary>
    /// 初始化 UnavailableStationHardware 实例。
    /// </summary>
    private UnavailableStationHardware() { }
    /// <summary>
    /// 按工位绑定独占申请本次执行所需的设备。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="requiredDevices">本次执行要求的设备种类。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    public Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default)
        => Task.FromException<IStationDevicesLease>(new InvalidOperationException("宿主未注册 IStationHardware 设备服务。"));
    /// <summary>
    /// 按工位绑定独占申请本次执行所需的设备。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="requests">本次需要申请的设备集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    public Task<IStationDevicesLease> AcquireAsync(IProcessContext context,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
        => Task.FromException<IStationDevicesLease>(new InvalidOperationException("宿主未注册 IStationHardware 设备服务。"));

    public Task<IStationDevicesLease> AcquireAsync(IStationHardwareBindings station, object owner,
        IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
        => Task.FromException<IStationDevicesLease>(new InvalidOperationException("宿主未注册 IStationHardware 设备服务。"));
}
