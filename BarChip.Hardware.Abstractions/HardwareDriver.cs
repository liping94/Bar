using Instrument.Interfaces;

namespace BarChip.Hardware.Abstractions;

/// <summary>已保存配置的最小设备快照；Kind 必须是单一设备类型。</summary>
public sealed record HardwareDevice(Guid Id, StationDeviceKinds Kind, string Name, string Model);

/// <summary>Connection 已打开且由运行服务拥有。工厂不得另建连接或执行测量/输出命令。</summary>
public sealed record HardwareDriverContext(HardwareDevice Device, ICommunication Connection);

public interface IHardwareDriverFactory
{
    bool Supports(StationDeviceKinds kind, string model);

    /// <summary>返回 ISourceMeter 或 ISpectrometer。工厂失败时负责清理尚未返回的驱动资源。</summary>
    ValueTask<object> CreateAsync(HardwareDriverContext context, CancellationToken cancellationToken);
}
