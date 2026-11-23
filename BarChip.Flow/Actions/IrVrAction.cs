using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.irvr","IRVR测试", Display = "IRVR测试",SupportsScript = true,Icon = "IrVr", Availability = FlowActionAvailability.Demonstration)]
public class IrVrAction : BaseAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "irvr测试";
   /// <summary>
   /// 逐点生成 IRVR 演示数据，并向当前反向电流通道追加采样点。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public override async Task ExecuteAsync(
      IProcessContext context,
      CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();

      var data = context.GetData<OperationRunData>();

      const int count = 1000;

      for (int i = 0; i < count; i++)
      {
         await context.WaitIfPausedAsync(cancellationToken);
         cancellationToken.ThrowIfCancellationRequested();

         // 电压 0～5 V，模拟电流单位 μA。
         double v = 5.0 * i / (count - 1);
         double current = 0.01 + 0.02 * (Math.Exp(v) - 1);
         data.AppendCurrentCurvePoint(OperationCurveSources.ReverseCurrent, v, current, "反向电流 (μA)");

         // 仅为当前 1000 点模拟演示放慢进度；接真实仪器后替换成采集等待。
         if ((i + 1) % 10 == 0) await Task.Delay(20, cancellationToken);
      }
   }
}
