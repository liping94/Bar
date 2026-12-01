using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

[HardwareModel("pss.13042", "PSS 13042", PhysicalChannelCount=4,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13042(InstrumentOption options) : PssSourceMeterBase(options);
