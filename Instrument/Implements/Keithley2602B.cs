using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

[HardwareModel("keithley.2602b", "Keithley 2602B", PhysicalChannelCount = 2,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11
    ])]
public sealed class Keithley2602B : SourceMeter
{
    public Keithley2602B(InstrumentOption options) : base(options)
    {
        ChannelA = new TspSmuChannel(this, 1, "a", "smua");
        ChannelB = new TspSmuChannel(this, 2, "b", "smub");
        RegisterChannel(ChannelA);
        RegisterChannel(ChannelB);
    }
    public TspSmuChannel ChannelA { get; }
    public TspSmuChannel ChannelB { get; }
}
