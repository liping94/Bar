using Instrument.Interfaces;

namespace Instrument.Implements;

[BarChip.Hardware.Core.HardwareModel("pss.13042", "PSS 13042",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public sealed class Pss13042(InstrumentOption options) : PssSourceMeterBase(options);
