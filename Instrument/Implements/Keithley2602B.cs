using Instrument.Interfaces;

namespace Instrument.Implements;

[Metadata.InstrumentModel("keithley.2602b", "Keithley 2602B", "TSP 双通道源表，固定通道 a / b。",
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
