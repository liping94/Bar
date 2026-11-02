using Instrument.Interfaces;

namespace Instrument.Implements;

[Metadata.InstrumentModel("pss.13041", "PSS 13041", "连接及原始命令可用；通道规格和测量协议待确认。",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public sealed class Pss13041 : PssSourceMeterBase
{
    public Pss13041(InstrumentOption options) : base(options) { }
}
