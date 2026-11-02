using Instrument.Interfaces;

namespace Instrument.Implements;

[Metadata.InstrumentModel("pss.13042", "PSS 13042", "连接及原始命令可用；通道规格和测量协议待确认。",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public sealed class Pss13042 : PssSourceMeterBase
{
    public Pss13042(InstrumentOption options) : base(options) { }
}
