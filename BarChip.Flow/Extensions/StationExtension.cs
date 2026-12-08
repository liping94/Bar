using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.Flow.Extensions;

public static class StationExtension
{
   extension(IProcessContext context)
   {
      /// <summary>
      /// 获取指定功能通道所绑定的设备标识key和其设置通道
      /// </summary>
      /// <param name="role"></param>
      /// <returns></returns>
      /// <exception cref="InvalidOperationException"></exception>
      public (string key, int channel) FindSource(StationSourceRole role)
      {
         var station = context.GetStationSettings<IStationHardwareBindings>();
         var (binding,ch) = station.FindSource(role) ?? throw new InvalidOperationException($"请配置 {role} 的源表和通道。"); ;
         return (binding.Key, ch);
      }
   }
}