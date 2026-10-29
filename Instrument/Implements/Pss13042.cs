using Instrument.Interfaces;

namespace Instrument.Implements;

[Metadata.InstrumentModel("pss.13042", "PSS 13042", "驱动骨架；源表接口、通道与协议档位待接入。",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
public class Pss13042 : Pss13041
{
   /// <summary>
   /// 初始化 Pss13042 实例。
   /// </summary>
   /// <param name="options">配置选项。</param>
   public Pss13042(InstrumentOption options) : base(options)
   {
   }

}
