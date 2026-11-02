using Instrument.Interfaces;

namespace Instrument.Implements;

[Metadata.InstrumentModel("pss.13043", "PSS 13043", "连接及原始命令可用；通道规格和测量协议待确认。",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public sealed class Pss13043 : PssSourceMeterBase
{
    public Pss13043(InstrumentOption options) : base(options) { }
}
