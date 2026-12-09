using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Extensions;
using BarChip.Flow.Measurements;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Switches.Interfaces;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;
using Spectrometer.Enums;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace BarChip.Flow.Actions;

/// <summary>
/// 光谱演示采集。扫描次数、测量点由流程执行器展开，Action 只采集当前实例，并示范读取工位光谱条件与原子租用多设备。
/// </summary>
[FlowAction("builtin.osa", "光谱测试", Display = "光谱测试", SupportsScript = true, Icon = "Osa",
   PointSource = OsaPoint.SourceId, RequiresCurve = true, Availability = FlowActionAvailability.Demonstration)]
public class OsaScanAction(IStationHardware hardware) : BaseAction
{
   /// <summary>名称。</summary>
   public override string Name => "光谱测试";

   [FlowParameter("执行次数", DefaultValue = 1, Description = "每个测量点的扫描次数", Order = 1, Maximum = 5, Minimum = 1, Required = true)]
   public int? ActionTimes { get; set; } = 1;

   [FlowParameter("中心波长 (nm)", DefaultValue = 1300d, Order = 2, Minimum = 400, Maximum = 1800, Required = true)]
   public double CenterWavelength { get; set; } = 1300;

   /// <summary>
   /// 读取工位光谱条件与当前点位覆盖参数、检查光谱仪/源表/光开关配置，并提交光谱模拟数据。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var point = data.CurrentPoint ?? throw new InvalidOperationException("光谱测试需要当前测量点。");

      // 1. 读取工位光谱总配置与当前逐点条件
      var spectral = data.Settings.SpectralCondition ?? new SpectralCondition();
      var pointCondition = point.Configuration<SpectralPointCondition>();
      var targetCenterNm = pointCondition.UseCenterWavelength ? pointCondition.CenterWavelength : spectral.CenterWavelength;
      var targetSpanNm = pointCondition.UseSpan ? pointCondition.Span : spectral.Span;

      // 2. 计算本点驱动电流（若启用 Ith 偏置叠加，则读取当前 Chip 上游 LIV 测得的 Ith）
      var latestIth = data.Result.LivResults.LastOrDefault()?.Ith;
      var driveCurrentMa = pointCondition.UsesIth && latestIth is { } ithMa
          ? ithMa + pointCondition.Value
          : pointCondition.Value;

      // 3. 检查工位设备绑定状态（未配置时打印推荐 Key 示例）
      var ldSource = context.TryFindSource(StationSourceRole.LdOutput);
      var osaBinding = context.TryFindDevice(StationDeviceKinds.Spectrometer);
      var oswBinding = context.TryFindDevice(StationDeviceKinds.OpticalSwitch);
      context.Log(
          $"OSA 点位[{point.Position}:{point.Name}] 参数：目标中心={targetCenterNm} nm, Span={targetSpanNm} nm, "
          + $"加电模式={pointCondition.AddFunItem?.AddMode}, 设定={driveCurrentMa:F2} (Ith参考={(latestIth?.ToString("F2") ?? "无")}), "
          + $"分析={spectral.AnalysisMode}, 第 {data.ScanNumber}/{ActionTimes ?? 1} 轮。");
      context.Log(
          $"OSA 设备检查：LD={(ldSource is { } ld ? $"{ld.Key}#CH{ld.Channel}" : "未配置(示例: Role=LdOutput)")}, "
          + $"光谱仪={(osaBinding is not null ? osaBinding.Key : "未配置(示例: Key=osa1)")}, "
          + $"光开关={(oswBinding is not null ? $"{oswBinding.Key}(端口 {oswBinding.OpticalPort?.ToString() ?? "未指定"})" : "未配置(可选 Key=osw1)")}。");

      // 实机接入时可调用 RunWithRealHardwareExampleAsync(...) 替代下面的演示模拟器。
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

   /// <summary>
   /// 实机接入示例：一次申请源表、光谱仪及可选光开关，切换光路并保持 LD 直流偏置完成光谱扫描后安全关断。
   /// </summary>
   private async Task RunWithRealHardwareExampleAsync(
       IProcessContext context,
       OperationRunData data,
       SpectralCondition spectral,
       SpectralPointCondition pointCondition,
       double driveCurrentMa,
       CancellationToken cancellationToken)
   {
      var (ldKey, ldChannelNumber) = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
      var osaKey = context.TryFindDevice(StationDeviceKinds.Spectrometer)?.Key ?? StationDeviceKeys.Spectrometer;
      var oswBinding = context.TryFindDevice(StationDeviceKinds.OpticalSwitch);

      var requests = new List<StationDeviceRequest>
      {
          new(StationDeviceKinds.SourceMeter, ldKey),
          new(StationDeviceKinds.Spectrometer, osaKey)
      };
      if (oswBinding is not null)
         requests.Add(new(StationDeviceKinds.OpticalSwitch, oswBinding.Key));

      // 在单次租约内同时锁定源表、光谱仪与光开关，避免通道占线或光路切换冲突
      using var devices = await hardware.AcquireAsync(context, requests, cancellationToken).ConfigureAwait(false);
      var ldChannel = devices.GetSourceMeter(ldKey).Channel(ldChannelNumber) as IDcSourceChannel
          ?? throw new NotSupportedException($"源表 {ldKey}#{ldChannelNumber} 不支持直流输出。");
      var osa = devices.GetSpectrometer(osaKey);

      if (oswBinding?.OpticalPort is { } port)
         await devices.GetOpticalSwitch(oswBinding.Key).SelectPortAsync(port, cancellationToken).ConfigureAwait(false);

      var centerNm = pointCondition.UseCenterWavelength ? pointCondition.CenterWavelength : spectral.CenterWavelength;
      var spanNm = pointCondition.UseSpan ? pointCondition.Span : spectral.Span;
      var widthThresholdDb = spectral.UseSpectralWidthAttenuation ? spectral.SpectralWidthAttenuation : (double?)null;
      var sweepSettings = new SpectrumSweepSettings
      {
         CenterWavelengthNm = centerNm,
         SpanNm = spanNm,
         ResolutionNm = pointCondition.UseResolution ? pointCondition.Resolution : 0.1,
         Analysis = spectral.AnalysisMode == SpectralAnalysisMode.Dfb
             ? SpectrumAnalysisSettings.Dfb(
                 widthThresholdDb: widthThresholdDb,
                 smsrMaskNm: spectral.UseMask ? spectral.Mask : null)
             : SpectrumAnalysisSettings.FabryPerot(widthThresholdDb: widthThresholdDb)
      };

      // 加电保持期间扫描光谱；无论正常结束还是取消/异常，WithDcOutputAsync 都会自动确认关断 LD 输出
      var measurement = await SourceMeterMeasurements.WithDcOutputAsync(
          ldChannel,
          level: driveCurrentMa / 1000.0,
          new SmuSourceSettings(SourceMode.Current, ComplianceLimit: 5.0) { SenseMode = SmuSenseMode.FourWire },
          async ct =>
          {
             await osa.InitializeAsync(new CommandOptions { CancellationToken = ct }).ConfigureAwait(false);
             return await osa.SweepAsync(sweepSettings, new CommandOptions
             {
                Timeout = TimeSpan.FromSeconds(30),
                CancellationToken = ct
             }).ConfigureAwait(false);
          },
          cancellationToken).ConfigureAwait(false);

      data.RecordSpectrum([.. measurement.Trace.WavelengthsNm], [.. measurement.Trace.PowersDbm]);
      data.RecordPoint(r => r.OsaPoints, new OsaPoint
      {
         CenterWavelength = measurement.Analysis?.CenterWavelengthNm,
         PeakPower = measurement.Analysis?.PeakPowerDbm,
         SmSr = measurement.Analysis?.SmsrDb ?? measurement.Analysis?.LeftSmsrDb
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
