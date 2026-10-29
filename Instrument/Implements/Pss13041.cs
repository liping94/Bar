using Instrument.Interfaces;

namespace Instrument.Implements;

[Metadata.InstrumentModel("pss.13041", "PSS 13041", "驱动骨架；源表接口、通道与协议档位待接入。",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public class Pss13041 : SourceMeter
{
   /// <summary>
   /// 初始化 Pss13041 实例。
   /// </summary>
   /// <param name="options">配置选项。</param>
   public Pss13041(InstrumentOption options) : base(options)
   {
   }

}
