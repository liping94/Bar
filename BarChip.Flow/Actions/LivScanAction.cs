using BarChip.Flow.Operation;
using FlowEngine;

using BarChip.Hardware.Abstractions;

namespace BarChip.Flow.Actions;

/// <summary>
/// 初始化 LivScanAction 实例。
/// </summary>
/// <param name="hardware">硬件访问服务。</param>
[FlowAction(LivScanAction.ActionId, "Liv测试", Display = "LD芯片加电测试", SupportsScript = true, Icon = "Liv", RequiresCurve = true, Availability = FlowActionAvailability.Demonstration)]
public class LivScanAction(IStationHardware hardware) : BaseAction
{
   public const string ActionId = "builtin.liv";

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
      //using var devices = await hardware.AcquireAsync(context,
      //   new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, StationDeviceKeys.SourceMeter) }, cancellationToken);
      //var sourceMeter = devices.GetSourceMeter(StationDeviceKeys.SourceMeter);
      //context.Log($"LIV 已取得当前工位源表，通道：{string.Join(", ", sourceMeter.Channels.Select(c => c.Name))}。" +
      //            "当前仅完成设备访问，尚未执行 LIV 扫描算法。");
      //// 在这个 using 作用域内实现扫描；长循环检查暂停及取消，异常时也会释放设备使用权。
      cancellationToken.ThrowIfCancellationRequested();

      var data = context.GetData<OperationRunData>();
      var eaScan = data.Settings.LivCondition?.GetEnabledEaScans().ElementAtOrDefault(data.ScanNumber - 1);
      if (eaScan is not null)
      {
         var eaState = eaScan.EaBiased ? $"{eaScan.EaVoltage:G} V" : "悬空";
         context.Log($"LIV 演示第 {data.ScanNumber} 轮，EA {eaState}。");
      }
      var slim = new LivSimulator(seed: 42);
      var liv = slim.Generate(0, 500, 1);
      // 单值结果取第一轮；各轮曲线仍按扫描序号独立保存。
      if (data.ScanNumber == 1) data.Result.Ith = slim.IthMa;
      data.RecordCurrentCurves(liv.Select(p=>p.CurrentMa).ToArray(), [new OperationCurveChannel("voltage", liv.Select(p => p.VoltageV).ToArray()), new OperationCurveChannel("po", liv.Select(p => p.PowerMw).ToArray()),
      new OperationCurveChannel("im",liv.Select(p=>p.MonitorMw).ToArray()),new OperationCurveChannel("se",liv.Select(p=>p.SeWa).ToArray()),new OperationCurveChannel("rd",liv.Select(p=>p.RdOhm).ToArray())]);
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

   public List<LivPoint> Generate(double startMa = 0, double stopMa = 500, double stepMa = 1)
   {
      if (stepMa <= 0) throw new ArgumentOutOfRangeException(nameof(stepMa));
      var pts = new List<LivPoint>();

      // 1) 理想模型
      for (double i = startMa; i <= stopMa + 1e-9; i += stepMa)
      {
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
      int w = Math.Max(1, (int)(2 / stepMa)); // ±2mA 窗口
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
