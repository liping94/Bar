using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

[HardwareModel("pss.13043", "PSS 13043", PhysicalChannelCount = 4,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13043(InstrumentOption options) : PssSourceMeterBase(options);
