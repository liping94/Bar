using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

/// <summary>普赛斯 SM13041 四通道源表。</summary>
[HardwareModel("pss.13041", "PSS 13041", PhysicalChannelCount = IndependentChannelCount,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13041 : PssSourceMeterBase
{
    /// <summary>使用已配置的连接创建 SM13041 驱动。</summary>
    public Pss13041(InstrumentOption options) : base(options) { }
}
