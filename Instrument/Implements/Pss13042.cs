using Instrument.Interfaces;

namespace Instrument.Implements;

[Instrument.Metadata.InstrumentModel("pss.13042", "PSS 13042", "驱动骨架；源表接口、通道与协议档位待接入。", Aliases = new[] { "Pss13042" })]
public class Pss13042 : Pss13041
{
   /// <summary>
   /// 初始化 Pss13042 实例。
   /// </summary>
   /// <param name="options">配置选项。</param>
   public Pss13042(InstrumentOptions options) : base(options)
   {
   }

   /// <summary>
   /// 初始化 Pss13042 实例。
   /// </summary>
   /// <param name="communication">仪器通信连接。</param>
   public Pss13042(ICommunication communication) : base(communication)
   {
   }
}
