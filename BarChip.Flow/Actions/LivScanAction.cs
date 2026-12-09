using System.Globalization;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Configuration;
using BarChip.Flow.Extensions;
using BarChip.Flow.Measurements;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;

namespace BarChip.Flow.Actions;

/// <summary>按工位条件生成 LIV 演示结果和曲线，并示范如何读取工位/系统参数及申请源表与 DMM 同步采集。</summary>
[FlowAction(ActionId, "Liv测试", Display = "LD芯片加电测试", SupportsScript = true, Icon = "Liv",
   RequiresCurve = true, Availability = FlowActionAvailability.Demonstration,
   ResultPointSourceId = LivScanResult.SourceId, SingleScanOnly = true)]
public class LivScanAction(IStationHardware hardware) : BaseAction, IStationFlowNodeValidator
{
   public const string ActionId = "builtin.liv";

   [FlowParameter("LIV 条件索引", Description = "从 1 开始，对应工位参数页的条件顺序。",
      DefaultValue = "", Required = true, Minimum = 1, Maximum = int.MaxValue)]
   public int Index { get; set; }

   /// <summary>名称。</summary>
   public override string Name => "Liv测试";

   /// <summary>
   /// 读取工位 LIV 参数与系统配置、检查硬件绑定状态，并生成演示数据提交到当前图表与结果。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var condition = data.Settings.GetLivCondition(Index);
      var count = ScanCount(condition, Index);

      // 1. 读取系统级公共参数与机台设置（试运行或正式生产均由上下文提供快照）
      var plan = context.TryGetCommonSettings<ITestPlanSettings>();
      var common = plan?.CommonTestSettings;
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;
      var lineFreqHz = machine?.LineFrequencyHz ?? 50;
      var calibration = data.Settings.Calibration;

      // 2. 读取当前工位下 LIV 相关计量组与联动偏置
      var ithCount = condition.Metering.Find(DataType.Ith)?.ConditionItems.Count ?? 0;
      var vfCount = condition.Metering.Find(DataType.Vf)?.ConditionItems.Count ?? 0;

      // 3. 检查工位设备绑定；若尚未配置真实设备，则记录推荐的 Role / Key 举例而不中断演示
      var ldSource = context.TryFindSource(StationSourceRole.LdOutput);
      var frontSource = context.TryFindSource(StationSourceRole.FrontMeasurement);
      var backSource = context.TryFindSource(StationSourceRole.BackMeasurement);
      var eaSource = context.TryFindSource(StationSourceRole.EaOutput);
      var soaSource = context.TryFindSource(StationSourceRole.SoaOutput);
      var dmmBinding = context.TryFindDevice(StationDeviceKinds.DigitalMultimeter);

      context.Log(
          $"LIV[{Index}] 参数：I={condition.StartCurrent}~{condition.EndCurrent} mA (步进 {condition.StepCurrent} mA, {count} 点), "
          + $"时序={condition.TimingMode}, 积分={condition.IntegrationTime} μs (市电 {lineFreqHz} Hz), "
          + $"计量点 Ith={ithCount}/Vf={vfCount}, 前光系数={calibration.FrontCoefficient:G4}, "
          + $"LIV前恒流检查={(common?.LivConstantCurrentCheckEnabled == true ? $"{common.LivConstantCurrent} mA" : "关闭")}。");
      context.Log(
          $"LIV[{Index}] 设备检查：LD={(ldSource is { } ld ? $"{ld.Key}#CH{ld.Channel}" : "未配置(示例: Role=LdOutput -> smu1#CH1)")}，"
          + $"前光={(frontSource is { } pd ? $"{pd.Key}#CH{pd.Channel}" : "未配置(示例: Role=FrontMeasurement 或 DMM dmm1)")}，"
          + $"背光={(backSource is { } mpd ? $"{mpd.Key}#CH{mpd.Channel}" : "未配置")}，"
          + $"EA={(eaSource is { } ea ? $"{ea.Key}#CH{ea.Channel}" : "未配置")}，"
          + $"SOA={(soaSource is { } soa ? $"{soa.Key}#CH{soa.Channel}" : "未配置")}，"
          + $"DMM={(dmmBinding is not null ? dmmBinding.Key : "未配置(示例: Key=dmm1)")}。");

      // 实机接入时：当所需硬件已在工位绑定并连接，可调用 RunWithRealHardwareExampleAsync 替代下方模拟代码。
      var slim = new LivSimulator(seed: 42);
      var liv = slim.Generate(condition.StartCurrent, condition.StepCurrent, new Random().Next(400,500));
      data.RecordCurrentCurves([.. liv.Select(p => p.CurrentMa)], [new OperationCurveChannel("voltage",
            [.. liv.Select(p => p.VoltageV)]), new OperationCurveChannel("po", [.. liv.Select(p => p.PowerMw)]),
      new OperationCurveChannel("im", [.. liv.Select(p => p.MonitorMw)]),new OperationCurveChannel("se",
         [.. liv.Select(p => p.SeWa)]),new OperationCurveChannel("rd", [.. liv.Select(p => p.RdOhm)])]);
      //data.RecordLivResult(new LivScanResult { Ith = slim.IthMa });
   }

   /// <summary>
   /// 实机接入示例（供参考和切换实机时直接复用）：
   /// 展示如何按用途解析多路源表（合并同一物理源表并携带冻结档位校验）+ 可选 DMM 一次申请租约、单位换算与安全偏置关断。
   /// 若工位未配置真实硬件，代码中用示例 Key（例如 <c>smu1</c>、<c>dmm1</c>）演示写法。
   /// </summary>
   private async Task RunWithRealHardwareExampleAsync(
       IProcessContext context,
       OperationRunData data,
       LivCondition condition,
       int pointCount,
       int lineFrequencyHz,
       CancellationToken cancellationToken)
   {
      // 1) 解析源表用途与通道（若工位未配置，可先用 TryFindSource 判断，或直接使用 FindSource 抛出明确配置提示）
      var ld = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
      var ea = condition.EaBias.Mode != BiasMode.Off ? context.TryFindSource(StationSourceRole.EaOutput) : null;
      var soa = condition.SoaBias.Mode != BiasMode.Off ? context.TryFindSource(StationSourceRole.SoaOutput) : null;
      var dmmKey = context.TryFindDevice(StationDeviceKinds.DigitalMultimeter)?.Key ?? "dmm1";

      // 2) 同一台多通道源表承担多个用途时，按 Key 合并为一条 StationDeviceRequest，避免重复申请报错；同时携带冻结档位校验
      var rangeByKey = new Dictionary<string, List<SourceRangeRequest>>(StringComparer.Ordinal);
      void AddRange(string deviceKey, SourceRangeRequest? range)
      {
         if (range is null) return;
         if (!rangeByKey.TryGetValue(deviceKey, out var list)) rangeByKey[deviceKey] = list = [];
         if (list.All(existing => existing.Role != range.Role)) list.Add(range);
      }

      AddRange(ld.Key, condition.CurrentRange.TryToRangeRequest(SourceRangeRole.Current));
      AddRange(ld.Key, condition.VoltageRange.TryToRangeRequest(SourceRangeRole.Voltage));

      var requests = new List<StationDeviceRequest>();
      foreach (var key in new[] { ld.Key, ea?.Key, soa?.Key }.OfType<string>().Distinct(StringComparer.Ordinal))
      {
         var ranges = rangeByKey.TryGetValue(key, out var list) ? list.ToArray() : [];
         requests.Add(new StationDeviceRequest(StationDeviceKinds.SourceMeter, key) { Ranges = ranges });
      }
      requests.Add(new StationDeviceRequest(StationDeviceKinds.DigitalMultimeter, dmmKey));

      // 3) 一次申请本次所需的全部设备（严禁在租约内再次嵌套 AcquireAsync）
      using var lease = await hardware.AcquireAsync(context, requests, cancellationToken).ConfigureAwait(false);
      var ldSweep = lease.GetSourceMeter(ld.Key).Channel(ld.Channel) as ISmuSweepChannel
          ?? throw new NotSupportedException($"通道 {ld.Key}#{ld.Channel} 不支持线性扫描。");
      var eaChannel = ea is { } eaBind ? lease.GetSourceMeter(eaBind.Key).Channel(eaBind.Channel) as IDcSourceChannel : null;
      var soaChannel = soa is { } soaBind ? lease.GetSourceMeter(soaBind.Key).Channel(soaBind.Channel) as IDcSourceChannel : null;
      var digitizer = lease.GetDigitalMultimeter(dmmKey) as ITriggeredDigitizer;

      // 4) 单位换算：界面/条件使用 mA、μs；Instrument 驱动统一使用 SI 单位（A、V、TimeSpan）
      var startAmps = condition.StartCurrent / 1000.0;
      var endAmps = condition.EndCurrent / 1000.0;
      var period = StationExtension.FromMicroseconds(condition.IsPulse ? condition.PulsePeriod : condition.ContinuousPeriod);
      TimeSpan? pulseWidth = condition.IsPulse ? StationExtension.FromMicroseconds(condition.PulseWidth) : null;
      var nplc = Math.Clamp(condition.IntegrationTime / 1e6 * lineFrequencyHz, 0.001, 25);
      var sourceSettings = new SmuSourceSettings(SourceMode.Current, ComplianceLimit: 5.0)
      {
         SourceRange = condition.CurrentRange is { } curRange ? curRange.Value / 1000.0 : null,
         SenseMode = SmuSenseMode.FourWire
      };
      var sweep = new SmuSweepSettings(sourceSettings, startAmps, endAmps, pointCount, period)
      {
         PulseWidth = pulseWidth,
         Measurement = new SmuMeasurementSettings
         {
            Nplc = nplc,
            Delay = StationExtension.FromMicroseconds(condition.VfSamplingDelay),
            VoltageRangeVolts = condition.VoltageRange?.Value
         },
         Trigger = digitizer is not null
             ? new SmuTriggerSettings { OutputLines = [1], OutputPulseWidth = StationExtension.FromMicroseconds(10) }
             : new SmuTriggerSettings()
      };

      // 5) 先开启联动直流偏置，并在 try/finally 中确保无论成功或异常均安全关断
      try
      {
         if (eaChannel is not null && condition.EaBias.Value is { } eaVal)
            eaChannel.EnableOutput(
                condition.EaBias.Mode == BiasMode.Current ? eaVal / 1000.0 : eaVal,
                new SmuSourceSettings(condition.EaBias.Mode == BiasMode.Current ? SourceMode.Current : SourceMode.Voltage, 0.1),
                cancellationToken);
         if (soaChannel is not null && condition.SoaBias.Value is { } soaVal)
            soaChannel.EnableOutput(
                condition.SoaBias.Mode == BiasMode.Current ? soaVal / 1000.0 : soaVal,
                new SmuSourceSettings(condition.SoaBias.Mode == BiasMode.Current ? SourceMode.Current : SourceMode.Voltage, 2.5),
                cancellationToken);

         IReadOnlyList<SmuSweepPoint> points;
         if (digitizer is not null)
         {
            var dmmSettings = new DmmTriggerSettings(MeasurementFunction.Current, Range: 0.01, SampleRate: 1_000_000)
            {
               Delay = StationExtension.FromMicroseconds(condition.PoSamplingDelay)
            };
            var sync = SynchronizedSmuMeasurements.RunSweep(ldSweep, sweep, digitizer, dmmSettings,
                new CommandOptions { Timeout = TimeSpan.FromSeconds(30), CancellationToken = cancellationToken });
            points = sync.SourcePoints;
            // 示例：sync.Samples[i].Value * data.Settings.Calibration.FrontCoefficient 可换算校准后光功率
         }
         else
         {
            points = ldSweep.RunSweep(sweep, new CommandOptions { Timeout = TimeSpan.FromSeconds(30), CancellationToken = cancellationToken });
         }

         var currentsMa = points.Select(p => p.Reading.CurrentAmps * 1000.0).ToArray();
         var voltagesV = points.Select(p => p.Reading.VoltageVolts * data.Settings.Calibration.VoltageCoefficient).ToArray();
         data.RecordCurrentCurves(currentsMa, [new OperationCurveChannel("voltage", voltagesV)]);
      }
      finally
      {
         soaChannel?.DisableOutput();
         eaChannel?.DisableOutput();
      }
   }

   /// <summary>校验流程节点与工位 LIV 条件索引及扫描步进是否匹配。</summary>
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
