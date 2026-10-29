using Instrument.Interfaces;

namespace BarChip.Hardware.Abstractions;

/// <summary>
/// 已保存配置的最小设备快照；Kind 必须是单一设备类型。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Kind">种类。</param>
/// <param name="Name">名称。</param>
/// <param name="Model">型号或编辑模型。</param>
public sealed record HardwareDevice(Guid Id, StationDeviceKinds Kind, string Name, string Model);

/// <summary>
/// Connection 已打开且由运行服务拥有，ConnectionMode 为其实际接口。工厂不得另建连接或执行测量/输出命令。
/// </summary>
/// <param name="Device">设备配置。</param>
/// <param name="Connection">通信连接。</param>
/// <param name="ConnectionMode">已经打开的连接所使用的接口。</param>
public sealed record HardwareDriverContext(HardwareDevice Device, ICommunication Connection, InstrumentConnectionMode ConnectionMode);

public interface IHardwareDriverFactory
{
    /// <summary>
    /// 判断驱动是否支持指定设备型号。
    /// </summary>
    /// <param name="kind">种类。</param>
    /// <param name="model">型号或编辑模型。</param>
    /// <returns>驱动是否支持指定设备型号的判断结果。</returns>
    bool Supports(StationDeviceKinds kind, string model);

    /// <summary>
    /// 返回 ISourceMeter 或 ISpectrometer。工厂失败时负责清理尚未返回的驱动资源。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>根据设备种类和型号创建的驱动实例。</returns>
    ValueTask<object> CreateAsync(HardwareDriverContext context, CancellationToken cancellationToken);
}
