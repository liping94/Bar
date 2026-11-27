using Instrument.Interfaces;

namespace Instrument.Implements;

[BarChip.Hardware.Core.HardwareModel("pss.13043", "PSS 13043",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public sealed class Pss13043(InstrumentOption options) : PssSourceMeterBase(options);
