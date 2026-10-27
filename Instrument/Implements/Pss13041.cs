using Instrument.Interfaces;

namespace Instrument.Implements;

[Instrument.Metadata.InstrumentModel("pss.13041", "PSS 13041", "驱动骨架；源表接口、通道与协议档位待接入。", Aliases = new[] { "Pss13041" })]
public class Pss13041 : InstrumentBase
{
   /// <summary>
   /// 初始化 Pss13041 实例。
   /// </summary>
   /// <param name="options">配置选项。</param>
   public Pss13041(InstrumentOptions options) : base(options)
   {
   }

   /// <summary>
   /// 初始化 Pss13041 实例。
   /// </summary>
   /// <param name="communication">仪器通信连接。</param>
   public Pss13041(ICommunication communication) : base(communication)
   {
   }
}
