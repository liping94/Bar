using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

/// <summary>单通道 2601B-PULSE，包含常规 TSP 模式和独立的快速电流脉冲硬件。</summary>
[HardwareModel("keithley.2601b-pulse", "Keithley 2601B-PULSE", PhysicalChannelCount = 1,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11])]
public sealed class Keithley2601BPulse : SourceMeter
{
   /// <summary>将物理通道 1 登记为具有专用 Pulser 能力的 TSP 通道 smua。</summary>
   public Keithley2601BPulse(InstrumentOption options) : base(options)
   {
      ChannelA = new TspFastPulseChannel(this);
      RegisterChannel(ChannelA);
   }

   /// <summary>仪器唯一的源测通道，对应工位通道号 1。</summary>
   public TspFastPulseChannel ChannelA { get; }
}
