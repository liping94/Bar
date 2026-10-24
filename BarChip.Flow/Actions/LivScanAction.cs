using FlowEngine;

using BarChip.Hardware.Abstractions;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.liv", "Liv测试", Display = "LD芯片加电测试", SupportsScript = true,Icon = "Liv")]
public class LivScanAction(IStationHardware hardware) : IFlowAction
{
   public string Name => "Liv测试";


   [FlowParameter("执行次数", DefaultValue = 1, Description = "Liv扫描循环扫描次数", Order = 1, Maximum = 5, Minimum = 1, Required = true)]
   public int? ActionTimes { get; set; } = 1;

   public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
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
      var power = new double[count];

      for (int i = 0; i < count; i++)
      {
         cancellationToken.ThrowIfCancellationRequested();
         if (i % 100 == 0) await context.WaitIfPausedAsync(cancellationToken);

         // 演示数据：电流 mA、光功率 mW、正向电压 V；实际仪器接入时替换采样。
         current[i] = 100.0 * i / (count - 1);
         power[i] = Math.Max(0, current[i] - 20) * .55;
         voltage[i] = .8 + current[i] * .012;
      }
      data.RecordCurrentCurves(current, [new OperationCurveChannel("voltage",voltage),new OperationCurveChannel("po",power)]);
   }
}
