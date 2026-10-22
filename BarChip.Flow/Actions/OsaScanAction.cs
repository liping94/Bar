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
         StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer, cancellationToken);
      context.Log($"工位:{context.Station.Name}-光谱仪:{devices.Spectrometer}");
   }
}