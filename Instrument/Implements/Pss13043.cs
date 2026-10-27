using Instrument.Interfaces;

namespace Instrument.Implements;

[Instrument.Metadata.InstrumentModel("pss.13043", "PSS 13043", "驱动骨架；源表接口、通道与协议档位待接入。", Aliases = new[] { "Pss13043" })]
public class Pss13043 : Pss13042
{
   /// <summary>
   /// 初始化 Pss13043 实例。
   /// </summary>
   /// <param name="options">配置选项。</param>
   public Pss13043(InstrumentOptions options) : base(options)
   {
   }

   /// <summary>
   /// 初始化 Pss13043 实例。
   /// </summary>
   /// <param name="communication">仪器通信连接。</param>
   public Pss13043(ICommunication communication) : base(communication)
   {
   }
}
