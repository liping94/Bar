using BarChip.Flow.Operation;
using FlowEngine;

using BarChip.Hardware.Abstractions;

namespace BarChip.Flow.Actions;

/// <summary>
/// 初始化 LivScanAction 实例。
/// </summary>
/// <param name="hardware">硬件访问服务。</param>
[FlowAction("builtin.liv", "Liv测试", Display = "LD芯片加电测试", SupportsScript = true, Icon = "Liv", RequiresCurve = true, Availability = FlowActionAvailability.Demonstration)]
public class LivScanAction(IStationHardware hardware) : BaseAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "Liv测试";


   /// <summary>
   /// 执行次数。
   /// </summary>
   [FlowParameter("执行次数", DefaultValue = 1, Description = "Liv扫描循环扫描次数", Order = 1, Maximum = 5, Minimum = 1, Required = true)]
   public int? ActionTimes { get; set; } = 1;

   /// <summary>
   /// 生成 LIV 演示数据，并将电压和功率通道提交到当前图表。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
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
      data.RecordCurrentCurves(current, [new OperationCurveChannel("voltage", voltage), new OperationCurveChannel("po", power)]);
   }
}
