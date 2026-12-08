using TcpCommunication.Communication.Constants;
using TcpCommunication.Communication.Models;

namespace TcpCommunication.Extensions;

public static class CommunicationExtension
{
   extension(ITcpCommunicationClient client)
   {
      /// <summary>
      /// 温度控制
      /// </summary>
      /// <param name="stationIndex">工位索引</param>
      /// <param name="target">目标温度</param>
      /// <param name="offset">温度阈值</param>
      public async Task<bool> SetTemperature(int stationIndex, double target, double offset)
      {
         var result = await client.SendAndWaitAsync<Command<ParamData>, Command<ResultData>>(new Command<ParamData>
         {
            CommandName = Commands.ControlTemp,
            Data = new ParamData
            {
               Station = stationIndex,
               TargetTemp = target,
               TargetTempOffset = offset
            }
         });
         return result is { Code: 0, Data: not null, CommandName: Commands.ControlTemp };
      }
   }
}