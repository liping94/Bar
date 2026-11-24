using BarChip.Common.Models;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>
/// 光谱演示采集。扫描次数、测量点由流程执行器展开，Action 只采集当前实例。
/// </summary>
[FlowAction("builtin.osa", "光谱测试", Display = "光谱测试", SupportsScript = true, Icon = "Osa",
   PointSource = "osa", RequiresCurve = true, Availability = FlowActionAvailability.Demonstration)]
public class OsaScanAction : BaseAction
{
   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "光谱测试";
   [FlowParameter("执行次数", DefaultValue = 1, Description = "每个测量点的扫描次数", Order = 1, Maximum = 5, Minimum = 1, Required = true)]
   public int? ActionTimes { get; set; } = 1;

   [FlowParameter("中心波长 (nm)", DefaultValue = 1300d, Order = 2, Minimum = 400, Maximum = 1800, Required = true)]
   public double CenterWavelength { get; set; } = 1300;
   /// <summary>
   /// 分批生成当前测量点的光谱模拟数据。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var data = context.GetData<OperationRunData>();
      var point = data.CurrentPoint ?? throw new InvalidOperationException("光谱测试需要当前测量点。");
      if (!double.IsFinite(CenterWavelength) || CenterWavelength is < 400 or > 1800)
         throw new InvalidOperationException("光谱中心波长必须在 400–1800 nm 范围内。");

      // 相同工位/Chip/点位/扫描生成稳定差异，避免并行工位共用随机数状态。
      var stationOffset = BitConverter.ToUInt32(data.StationId.ToByteArray(), 0) % 17 * .025;
      var center = CenterWavelength + stationOffset + point.Position * .035 + (data.ScanNumber - 1) * .08;
      var peak = -12d - point.Position % 7 * .35 - (data.ChipNumber - 1) % 5 * .15;
      const int count = 401;
      const int batchSize = 32;
      const double span = 35;
      for (var start = 0; start < count; start += batchSize)
      {
         await context.WaitIfPausedAsync(cancellationToken);
         cancellationToken.ThrowIfCancellationRequested();
         var length = Math.Min(batchSize, count - start);
         var wavelength = new double[length];
         var intensity = new double[length];
         for (var i = 0; i < length; i++)
         {
            var index = start + i;
            wavelength[i] = CenterWavelength - span / 2 + span * index / (count - 1);
            var delta = wavelength[i] - center;
            // 以线性功率叠加主峰、旁模和底噪，再转换为 dBm。
            var main = Math.Pow(10, peak / 10) * Math.Exp(-.5 * Math.Pow(delta / .36, 2));
            var side = Math.Pow(10, (peak - 24) / 10) * Math.Exp(-.5 * Math.Pow((delta + 1.8) / .27, 2));
            var floor = Math.Pow(10, (-72 + 1.2 * Math.Sin(index * 1.73 + point.Position)) / 10);
            intensity[i] = 10 * Math.Log10(main + side + floor);
         }
         data.AppendCurrentCurvePoints(wavelength, [new OperationCurveChannel("intensity", intensity)]);
         // 分批上报，100ms 预览节流期间也能看到曲线逐步增长。
         await Task.Delay(40, cancellationToken);
      }
      data.Wavelength = center;
      data.RecordPoint(r => r.OsaPoints, new OsaPoint { CenterWavelength = center, PeakPower = peak, SmSr = 24 });
      context.Log($"光谱演示：{point.Name}，扫描 {data.ScanNumber}，{count} 点，中心波长 {center:F3} nm。");
   }
}
