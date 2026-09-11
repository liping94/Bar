using Instrument.Types;

namespace Instrument;

public interface IInstrument
{
     /// <summary>
     /// 连接
     /// </summary>
     /// <returns></returns>
     bool Connect();
     
     /// <summary>
     /// 断开连接
     /// </summary>
     /// <returns></returns>
     bool Disconnect();
}