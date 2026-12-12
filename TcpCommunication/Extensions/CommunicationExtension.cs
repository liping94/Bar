using TcpCommunication.Communication.Constants;
using TcpCommunication.Communication.Models;
using TcpCommunication.Models;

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
      /// <param name="timeout">超时时间</param>
      /// <param name="toke">令牌</param>
      public async Task<bool> SetTemperature(int stationIndex, double target, double offset, TimeSpan? timeout = null, CancellationToken? toke = null)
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
         }, timeout, toke ?? CancellationToken.None);
         return result is { Code: 0, Data: not null, CommandName: Commands.ControlTemp };
      }

      /// <summary>
      /// 进行Ocr识别
      /// </summary>
      /// <param name="ocr">参数对象</param>
      /// <param name="timeout">超时时间</param>
      /// <param name="toke">令牌</param>
      /// <returns></returns>
      public async Task<(bool status, string barNo, string chipNo, bool increase)> GetOcrId(OcrRecord ocr, TimeSpan? timeout = null, CancellationToken? toke = null)
      {
         var result =
            await client.SendAndWaitAsync<Command<ParamData>, Command<ResultData>>(new Command<ParamData>
            {
               CommandName = Commands.GetOcrId,
               Data = new ParamData
               {
                  Station = ocr.StationIndex,
                  OcrCount = ocr.OcrCount,
                  ChipTypeWide = ocr.ChipWidth,
                  ChipTypeLength = ocr.ChipHeight,
                  ChipTypeHeight = ocr.ChipThickness,
                  FirstChipPixel = (int)ocr.FirstChipPixel
               }
            }, timeout, toke ?? CancellationToken.None);
         if (result is { Code: 0, Data: not null } back)
            return (true, back.Data.BarCodeIds?.FirstOrDefault()!, back.Data.ChipIds?.FirstOrDefault()!,
               back.Data.IsChipIdIncrease);
         return (false, "", "", false);
      }

   }
}