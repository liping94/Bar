using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Switches.Interfaces;

/// <summary>按型号定义的回路名称切换电路。</summary>
public interface IElectricalSwitch : IInstrument
{
    /// <summary>完成切换并达到设备要求的稳定状态后返回，失败时抛出异常。</summary>
    Task SelectRouteAsync(string route, CancellationToken cancellationToken = default);
}
