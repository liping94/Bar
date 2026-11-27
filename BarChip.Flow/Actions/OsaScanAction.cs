using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>
/// 光谱演示采集。扫描次数、测量点由流程执行器展开，Action 只采集当前实例。
/// </summary>
[FlowAction("builtin.osa", "光谱测试", Display = "光谱测试", SupportsScript = true, Icon = "Osa",
   PointSource = OsaPoint.SourceId, RequiresCurve = true, Availability = FlowActionAvailability.Demonstration)]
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
   /// 生成并提交当前测量点的光谱模拟数据。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      var data = context.GetData<OperationRunData>();
      var point = data.CurrentPoint ?? throw new InvalidOperationException("光谱测试需要当前测量点。");
      //参数获取示例
      var condition = point.Configuration<CustomConditionItem>();
      var ith = data.Settings.MeteringCondition?.Find(DataType.Ith)?.ConditionItems;

      //var func = condition?.AddFunItem;
      //switch (func?.AddMode)
      //{
      //   case FuncAddMode.SpecifiedCur:
      //      var osa = condition as SingleConditionWithIth;
      //      break;
      //   case FuncAddMode.SpecifiedPower:
      //      var power = condition?.Value;
      //      break;
      //}

      // 执行器逐点调用 Action。按从 0 开始的点位顺序选择峰位、峰值和峰宽，首点沿用原曲线。
      var simulator = new OsaSimulator(42 + point.Position);
      switch (point.Position % 3)
      {
         case 1:
            simulator.CenterNm = 1307.5;
            simulator.PeakDbm = -18;
            simulator.WidthNm = 0.45;
            break;
         case 2:
            simulator.CenterNm = 1312.5;
            simulator.PeakDbm = -8;
            simulator.WidthNm = 0.85;
            break;
      }

      var spectrum = simulator.Generate(1300, 1320, 0.05);
      // 不同测量点共用 intensity 通道，写入时按当前点位的图表键区分。
      data.AppendCurrentCurvePoints("intensity",
         [.. spectrum.Select(sample => sample.WavelengthNm)],
         [.. spectrum.Select(sample => sample.PowerDbm)]);
      // 演示指标来自同一曲线生成器，统一写入当前配置点；接入硬件后替换为实际分析结果。
      data.RecordPoint(r => r.OsaPoints, new OsaPoint
      {
         CenterWavelength = simulator.CenterNm,
         PeakPower = simulator.PeakDbm,
         SmSr = simulator.SmsrDb
      });
   }
}



#region 模拟数据

public sealed class SpectrumPoint
{
   public double WavelengthNm { get; set; } // X: 波长 nm
   public double PowerDbm { get; set; }     // Y: 功率 dBm
}

public sealed class OsaSimulator(int? seed = null)
{
   // ---- 参数（按截图校准，可改） ----
   public double CenterNm = 1310;  // 中心波长
   public double PeakDbm = -12;   // 峰值功率
   public double WidthNm = 0.6;   // 主瓣FWHM(实际由OSA分辨率决定)
   public double FloorDbm = -70;   // 噪声底
   public double RippleDb = 0.8;   // 底噪周期纹波幅度
   public double RipplePeriodNm = 0.15;  // 纹波周期
   public double NoiseDb = 0.35;  // 随机噪声
   public double SmsrDb = 55;    // 边模抑制比(调小可看到明显边模)
   public double SideModeSpacingNm = 0.9;  // 边模间距

   private readonly Random _rng = seed.HasValue ? new Random(seed.Value) : new Random();

   public List<SpectrumPoint> Generate(double startNm = 1300, double stopNm = 1320, double stepNm = 0.05)
   {
      if (stepNm <= 0) throw new ArgumentOutOfRangeException(nameof(stepNm));
      var pts = new List<SpectrumPoint>();

      double sigma = WidthNm / 2.35482;          // FWHM -> 高斯σ
      double peakMw = DbmToMw(PeakDbm);
      double sideMw = peakMw * DbmToMw(-SmsrDb); // 边模幅度(线性)
      double sideSigma = sigma * 0.7;

      for (double wl = startNm; wl <= stopNm + 1e-9; wl += stepNm)
      {
         // 主模：线性域高斯叠加（dB域看就是截图那种抛物线裙边）
         double mw = peakMw * Gauss(wl, CenterNm, sigma);

         // 边模（可选，默认基本埋在底噪里）
         mw += sideMw * (Gauss(wl, CenterNm - SideModeSpacingNm, sideSigma)
                       + Gauss(wl, CenterNm + SideModeSpacingNm, sideSigma));

         // 噪声底：周期纹波 + 高斯随机噪声（在dB域加，更像真实OSA）
         double ripple = RippleDb * Math.Sin(2 * Math.PI * (wl - startNm) / RipplePeriodNm);
         double floorDbm = FloorDbm + ripple + NoiseDb * NextGauss();
         mw += DbmToMw(floorDbm);

         pts.Add(new SpectrumPoint
         {
            WavelengthNm = Math.Round(wl, 4),
            PowerDbm = 10 * Math.Log10(mw)
         });
      }
      return pts;
   }

   private static double Gauss(double x, double mu, double sigma)
   {
      double d = (x - mu) / sigma;
      return Math.Exp(-0.5 * d * d);
   }

   private static double DbmToMw(double dbm) => Math.Pow(10, dbm / 10.0);

   private double NextGauss() // Box-Muller
   {
      double u1 = 1.0 - _rng.NextDouble();
      double u2 = _rng.NextDouble();
      return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
   }
}

#endregion
