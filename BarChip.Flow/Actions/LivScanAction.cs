using System.Globalization;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Configuration;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>按工位条件生成 LIV 演示结果和曲线。</summary>
[FlowAction(ActionId, "Liv测试", Display = "LD芯片加电测试", SupportsScript = true, Icon = "Liv",
   RequiresCurve = true, Availability = FlowActionAvailability.Demonstration,
   ResultPointSourceId = LivScanResult.SourceId, SingleScanOnly = true)]
public class LivScanAction : BaseAction, IStationFlowNodeValidator
{
   public const string ActionId = "builtin.liv";

   [FlowParameter("LIV 条件索引", Description = "从 1 开始，对应工位参数页的条件顺序。",
      DefaultValue = "", Required = true, Minimum = 1, Maximum = int.MaxValue)]
   public int Index { get; set; }

   /// <summary>
   /// 名称。
   /// </summary>
   public override string Name => "Liv测试";

   /// <summary>
   /// 生成 LIV 演示数据，并将电压和功率通道提交到当前图表。
   /// </summary>
   /// <param name="context">执行上下文。</param>
   /// <param name="cancellationToken">用于取消操作的令牌。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      var data = context.GetData<OperationRunData>();
      var condition = data.Settings.GetLivCondition(Index);
      var count = ScanCount(condition, Index);
      var slim = new LivSimulator(seed: 42);
      var liv = slim.Generate(condition.StartCurrent, condition.StepCurrent, count);
      data.RecordCurrentCurves([.. liv.Select(p => p.CurrentMa)], [new OperationCurveChannel("voltage",
            [.. liv.Select(p => p.VoltageV)]), new OperationCurveChannel("po", [.. liv.Select(p => p.PowerMw)]),
      new OperationCurveChannel("im", [.. liv.Select(p => p.MonitorMw)]),new OperationCurveChannel("se",
         [.. liv.Select(p => p.SeWa)]),new OperationCurveChannel("rd", [.. liv.Select(p => p.RdOhm)])]);
      data.RecordLivResult(new LivScanResult { Ith = slim.IthMa });
   }

   /// <summary>
   /// 校验流程节点与工位 LIV 条件索引及扫描步进是否匹配。
   /// </summary>
   public void ValidateNode(FlowNode node, StationTestSettings settings)
   {
      if (node.Kind != FlowNodeKind.Action)
         throw new InvalidOperationException("须作为单颗 Chip 的动作执行。");
      if (!node.Parameters.TryGetValue(nameof(Index), out var text)
          || !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
          || index < 1)
         throw new InvalidOperationException("LIV 条件索引无效。");
      var condition = settings.GetLivCondition(index);
      if (node.Mode == FlowExecutionMode.BuiltIn) _ = ScanCount(condition, index);
   }

   internal static int ScanCount(LivCondition condition, int index)
   {
      var intervals = (condition.EndCurrent - condition.StartCurrent) / condition.StepCurrent;
      if (condition.StartCurrent < 0 || condition.StepCurrent <= 0 || !double.IsFinite(intervals)
          || intervals < 0 || intervals >= 100_000)
         throw new InvalidOperationException($"LIV {index} 的电流范围或步进无效，演示扫描最多支持 100,000 点。");
      var rounded = Math.Round(intervals);
      var whole = Math.Abs(intervals - rounded) <= 1e-9 ? rounded : Math.Floor(intervals);
      if (whole >= 100_000)
         throw new InvalidOperationException($"LIV {index} 的演示扫描最多支持 100,000 点。");
      return (int)whole + 1;
   }
}

#region 模拟数据


public sealed class LivPoint
{
   public double CurrentMa { get; set; } // X轴: 驱动电流 mA
   public double VoltageV { get; set; } // 蓝: 正向电压 V
   public double PowerMw { get; set; } // 红: 输出光功率 mW
   public double MonitorMw { get; set; } // 绿: 背光监控功率 mW
   public double SeWa { get; set; } // 黄: 斜效率 dP/dI, W/A
   public double RdOhm { get; set; } // 白: 动态电阻 dV/dI, Ω
}

public sealed class LivSimulator(int? seed = null)
{
   // ---- 器件参数（按截图校准，可改） ----
   public double IthMa = 30;    // 阈值电流 mA
   public double SlopeWa = 0.72;  // 斜效率 W/A（数值上 = mW/mA）
   public double VOnV = 1.2;   // 开启电压 V
   public double RsOhm = 8;     // 串联电阻 Ω
   public double RolloverMa = 500;   // 热滚降参考电流 mA
   public double RolloverDepth = 0.35;  // 到参考电流时功率下降比例
   public double MonitorRatio = 0.03;  // 背光/主光比例
   public double Noise = 0.003; // 测量噪声幅度(0.3%)

   private readonly Random _rng = seed.HasValue ? new Random(seed.Value) : new Random();

   internal List<LivPoint> Generate(double startMa, double stepMa, int count)
   {
      var pts = new List<LivPoint>(count);

      // 1) 理想模型
      for (var index = 0; index < count; index++)
      {
         var i = startMa + index * stepMa;
         // 电压：二极管开启拐点 + 串联电阻压降
         double v = VOnV * (1 - Math.Exp(-i / 2.0)) + RsOhm * i / 1000.0;

         double p;
         if (i <= IthMa)
         {
            p = 0.05 * Math.Pow(i / IthMa, 3); // 阈值下微弱自发辐射
         }
         else
         {
            double di = i - IthMa;
            double span = Math.Max(RolloverMa - IthMa, 1);
            double thermal = 1.0 - RolloverDepth * Math.Pow(di / span, 2); // 大电流热滚降
            p = SlopeWa * di * Math.Max(thermal, 0);
         }

         pts.Add(new LivPoint
         {
            CurrentMa = i,
            VoltageV = v,
            PowerMw = p,
            MonitorMw = p * MonitorRatio
         });
      }

      // 2) 中心差分求 SE(W/A) 和 Rd(Ω)，用无噪声数据保证曲线平滑
      int w = (int)Math.Clamp(2 / stepMa, 1, count); // ±2mA 窗口
      for (int k = 0; k < pts.Count; k++)
      {
         int a = Math.Max(k - w, 0);
         int b = Math.Min(k + w, pts.Count - 1);
         double dI_A = (pts[b].CurrentMa - pts[a].CurrentMa) / 1000.0; // 换算成 A
         if (dI_A > 0)
         {
            pts[k].SeWa = (pts[b].PowerMw - pts[a].PowerMw) / 1000.0 / dI_A;
            pts[k].RdOhm = (pts[b].VoltageV - pts[a].VoltageV) / dI_A;
         }
      }

      // 3) 叠加测量噪声，模拟真实采集
      foreach (var pt in pts)
      {
         pt.VoltageV = Math.Max(0, pt.VoltageV * (1 + Noise * Gauss()));
         pt.PowerMw = Math.Max(0, pt.PowerMw + 0.02 * Noise * Gauss());
         pt.MonitorMw = Math.Max(0, pt.PowerMw * MonitorRatio * (1 + Noise * Gauss()));
      }
      return pts;
   }

   // Box-Muller 高斯噪声
   private double Gauss()
   {
      double u1 = 1.0 - _rng.NextDouble();
      double u2 = _rng.NextDouble();
      return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
   }
}

#endregion
