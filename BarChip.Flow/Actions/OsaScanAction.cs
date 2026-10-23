using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.osa","光谱测试",Display = "光谱测试",SupportsScript = true,Icon = "Osa")]
public class OsaScanAction(IStationHardware hardware) : IFlowAction
{
   public string Name => "光谱测试";
   public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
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
