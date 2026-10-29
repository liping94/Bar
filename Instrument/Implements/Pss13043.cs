using Instrument.Interfaces;

namespace Instrument.Implements;

[Metadata.InstrumentModel("pss.13043", "PSS 13043", "驱动骨架；源表接口、通道与协议档位待接入。",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public class Pss13043 : Pss13042
{
   /// <summary>
   /// 初始化 Pss13043 实例。
   /// </summary>
   /// <param name="options">配置选项。</param>
   public Pss13043(InstrumentOption options) : base(options)
   {
   }

}
