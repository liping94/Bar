using FlowEngine;

using BarChip.Hardware.Abstractions;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.liv", "Liv扫描", Display = "源表加电扫描", SupportsScript = true,Icon = "Liv")]
public class LivScanAction(IStationHardware hardware) : IFlowAction
{
   public string Name => "Liv扫描";


   [FlowParameter("执行次数", DefaultValue = 1, Description = "Liv扫描循环扫描次数", Order = 1, Maximum = 5, Minimum = 1, Required = true)]
   public int? ActionTimes { get; set; } = 1;

   public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      using var devices = await hardware.AcquireAsync(context, StationDeviceKinds.SourceMeter, cancellationToken);
      var sourceMeter = devices.SourceMeter;
      context.Log($"LIV 已取得当前工位源表，通道：{string.Join(", ", sourceMeter.Channels.Select(c => c.Name))}。" +
                  "当前仅完成设备访问，尚未执行 LIV 扫描算法。");
      // 在这个 using 作用域内实现扫描；长循环检查暂停及取消，异常时也会释放设备使用权。
   }
}
