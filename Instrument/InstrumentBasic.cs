using Instrument.Types;

namespace Instrument;

/// <summary>
/// 仪表基类
/// </summary>
public abstract class InstrumentBasic : IInstrument
{
   public string? Description { get; set; }
   public ConnectMode ConnectMode { get; set; } = ConnectMode.Lan;
   public string? Ip { get; set; }
   public int? Port { get; set; }
   public string? ComName { get; set; }
   public bool Connect()
   {
      throw new NotImplementedException();
   }

   public bool Disconnect()
   {
      throw new NotImplementedException();
   }
}