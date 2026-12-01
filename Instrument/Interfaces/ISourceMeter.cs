using BarChip.Hardware.Core.Interfaces;

namespace Instrument.Interfaces;

/// <summary>
/// 源表基础接口。
/// </summary>
public interface ISourceMeter : IInstrument
{
    /// <summary>驱动实际创建的通道数量。</summary>
    int ChannelCount { get; }
    /// <summary>
    /// 获取仪表型号定义的全部通道。
    /// </summary>
    IReadOnlyCollection<ISmuChannel> Channels { get; }

    /// <summary>
    /// 获取指定逻辑名称的通道。
    /// </summary>
    /// <param name="name">通道逻辑名称，例如 a 或 b。</param>
    /// <returns>匹配的 SMU 通道。</returns>
    ISmuChannel Channel(string name);

}
