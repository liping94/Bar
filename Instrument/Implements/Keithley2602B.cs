using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;

namespace Instrument.Implements;

[HardwareModel("keithley.2602b", "Keithley 2602B", PhysicalChannelCount = 2,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11
    ])]
public sealed class Keithley2602B : SourceMeter
{
    public Keithley2602B(InstrumentOption options) : base(options)
    {
        RegisterChannel(new TspSmuChannel(this, "a", "smua"));
        RegisterChannel(new TspSmuChannel(this, "b", "smub"));
    }
    public ISmuChannel ChannelA => Channel("a");
    public ISmuChannel ChannelB => Channel("b");
}
