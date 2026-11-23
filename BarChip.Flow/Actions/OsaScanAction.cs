using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>
/// 初始化 OsaScanAction 实例。
/// </summary>
/// <param name="hardware">硬件访问服务。</param>
[FlowAction("builtin.osa","光谱测试",Display = "光谱测试",SupportsScript = true,Icon = "Osa", PointSource = "osa", RequiresCurve = true, Availability = FlowActionAvailability.Unimplemented)]
public class OsaScanAction(IStationHardware hardware) : BaseAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "光谱测试";
   /// <summary>
   /// 申请当前工位的源表与光谱仪租约，并记录设备访问信息。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      using var devices = await hardware.AcquireAsync(context,
         new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, StationDeviceKeys.SourceMeter),
            new StationDeviceRequest(StationDeviceKinds.Spectrometer, StationDeviceKeys.Spectrometer) }, cancellationToken);
      var sourceMeter = devices.GetSourceMeter(StationDeviceKeys.SourceMeter);
      var spectrometer = devices.GetSpectrometer(StationDeviceKeys.Spectrometer);
      context.Log($"工位:{context.Station.Name}-源表 Key:smu1-光谱仪 Key:osa1:{spectrometer}");
   }
}
