using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

/// <summary>单通道 2601B，使用 Series 2600B 的常规 TSP 源、测量与触发模型。</summary>
[HardwareModel("keithley.2601b", "Keithley 2601B", PhysicalChannelCount = 1,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11])]
public sealed class Keithley2601B : SourceMeter
{
    /// <summary>将物理通道 1 登记为 TSP 通道 smua。</summary>
    public Keithley2601B(InstrumentOption options) : base(options)
    {
        ChannelA = new TspSmuChannel(this, 1, "a", "smua");
        RegisterChannel(ChannelA);
    }

    /// <summary>仪器唯一的源测通道，对应工位通道号 1。</summary>
    public TspSmuChannel ChannelA { get; }
}
