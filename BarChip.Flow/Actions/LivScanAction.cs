using FlowEngine;

using BarChip.Hardware.Abstractions;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.liv", "Liv扫描", Display = "源表加电扫描", SupportsScript = true,Icon = "Liv")]
public class LivScanAction(IStationHardware hardware) : IFlowAction
{
   public string Name => "Liv扫描";


   [FlowParameter("执行次数", DefaultValue = 1, Description = "Liv扫描循环扫描次数", Order = 1, Maximum = 5, Minimum = 1, Required = true)]
   public int? ActionTimes { get; set; } = 1;

   public  Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      //using var devices = await hardware.AcquireAsync(context,
      //   new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, StationDeviceKeys.SourceMeter) }, cancellationToken);
      //var sourceMeter = devices.GetSourceMeter(StationDeviceKeys.SourceMeter);
      //context.Log($"LIV 已取得当前工位源表，通道：{string.Join(", ", sourceMeter.Channels.Select(c => c.Name))}。" +
      //            "当前仅完成设备访问，尚未执行 LIV 扫描算法。");
      //// 在这个 using 作用域内实现扫描；长循环检查暂停及取消，异常时也会释放设备使用权。
      cancellationToken.ThrowIfCancellationRequested();

      var data = context.GetData<OperationRunData>();

      const int count = 1000;
      var voltage = new double[count];
      var current = new double[count];

      for (int i = 0; i < count; i++)
      {
         cancellationToken.ThrowIfCancellationRequested();

         // 电压 0～5 V，模拟电流单位 μA。
         double v = 5.0 * i / (count - 1);
         voltage[i] = v;
         current[i] = 0.01 + 0.02 * (Math.Exp(v) - 1);
      }

      data.RecordIrvr("liv", voltage, current);

      return Task.CompletedTask;
   }
}
