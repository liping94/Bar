using Instrument.Interfaces;

namespace Instrument.Implements;

[BarChip.Hardware.Core.HardwareModel("pss.13041", "PSS 13041",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public sealed class Pss13041 : PssSourceMeterBase
{
    public Pss13041(InstrumentOption options) : base(options) { }
}
