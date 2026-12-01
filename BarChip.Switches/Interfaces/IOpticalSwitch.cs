using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Switches.Interfaces;

/// <summary>按型号定义的物理端口切换光路。</summary>
public interface IOpticalSwitch : IInstrument
{
    /// <summary>完成切换并达到设备要求的稳定状态后返回，失败时抛出异常。</summary>
    Task SelectPortAsync(int port, CancellationToken cancellationToken = default);
}
