using BarChip.Common.Models.Conditions;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Models;

namespace BarChip.Flow.Extensions;

public static class StationExtension
{
   extension(IProcessContext context)
   {
      /// <summary>
      /// 获取指定功能通道所绑定的设备标识key和其设置通道
      /// </summary>
      /// <param name="role">源表用途角色。</param>
      /// <returns>绑定 Key 与从 1 开始的物理通道号。</returns>
      /// <exception cref="InvalidOperationException">工位未配置指定用途的源表或通道。</exception>
      public (string key, int channel) FindSource(StationSourceRole role)
      {
         var station = context.GetStationSettings<IStationHardwareBindings>();
         var (binding, ch) = station.FindSource(role) ?? throw new InvalidOperationException($"请配置 {role} 的源表和通道。");
         return (binding.Key, ch);
      }

      /// <summary>
      /// 安全查询指定源表用途的绑定 Key 与物理通道；未配置或当前上下文不含设备绑定时返回 null。
      /// </summary>
      public (string Key, int Channel)? TryFindSource(StationSourceRole role)
      {
         var station = context.TryGetStationSettings<IStationHardwareBindings>();
         if (station?.FindSource(role) is not var (binding, channel)) return null;
         return (binding.Key, channel);
      }

      /// <summary>
      /// 安全查询当前工位绑定中指定类别的设备；传入 preferredKey 时按 Key 精确匹配，否则当且仅当同类别仅有一台设备时返回它。
      /// </summary>
      public StationDeviceBinding? TryFindDevice(StationDeviceKinds kind, string? preferredKey = null)
      {
         var station = context.TryGetStationSettings<IStationHardwareBindings>();
         if (station is null) return null;

         if (!string.IsNullOrWhiteSpace(preferredKey))
         {
            var normalized = StationDeviceKeys.Normalize(preferredKey);
            return station.DeviceBindings.SingleOrDefault(binding =>
                binding.Kind == kind && string.Equals(binding.Key, normalized, StringComparison.Ordinal));
         }

         var matches = station.DeviceBindings.Where(binding => binding.Kind == kind).ToArray();
         return matches.Length == 1 ? matches[0] : null;
      }

      /// <summary>
      /// 安全读取流程级公共配置；当前上下文未配置或类型不匹配时返回 null。
      /// </summary>
      public TSettings? TryGetCommonSettings<TSettings>() where TSettings : class
      {
         try { return context.GetCommonSettings<TSettings>(); }
         catch (InvalidOperationException) { return null; }
      }

      /// <summary>
      /// 安全读取当前工位级配置；当前上下文未配置或类型不匹配时返回 null。
      /// </summary>
      public TSettings? TryGetStationSettings<TSettings>() where TSettings : class
      {
         try { return context.GetStationSettings<TSettings>(); }
         catch (InvalidOperationException) { return null; }
      }
   }

   /// <summary>
   /// 将测试条件中的冻结档位快照转换为硬件租约校验所需的 <see cref="SourceRangeRequest"/>；未完整配置时返回 null。
   /// </summary>
   public static SourceRangeRequest? TryToRangeRequest(this InstrumentRange? range, SourceRangeRole role)
   {
      if (range is null
          || string.IsNullOrWhiteSpace(range.ModelId)
          || string.IsNullOrWhiteSpace(range.RangeId)
          || string.IsNullOrWhiteSpace(range.CapabilityVersion))
         return null;

      return new SourceRangeRequest(
          role,
          range.ModelId,
          range.RangeId,
          range.CapabilityVersion,
          range.DecimalValue,
          range.Unit);
   }

   /// <summary>将微秒数值换算为 <see cref="TimeSpan"/>（兼容 .NET 6，1 μs = 10 ticks）。</summary>
   public static TimeSpan FromMicroseconds(double microseconds)
      => TimeSpan.FromTicks((long)Math.Round(microseconds * 10));
}
