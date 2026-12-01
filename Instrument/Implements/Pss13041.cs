using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

[HardwareModel("pss.13041", "PSS 13041", PhysicalChannelCount = 4,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13041 : PssSourceMeterBase
{
    public Pss13041(InstrumentOption options) : base(options) { }
}
