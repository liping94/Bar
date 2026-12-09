using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Extensions;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.ea", "Ea测试", Display = "EA芯片加电测试", SupportsScript = true, Icon = "Ea", Availability = FlowActionAvailability.Demonstration)]
public class EaScanAction(IStationHardware hardware) : BaseAction
{
   /// <summary>名称。</summary>
   public override string Name => "Ea芯片加电测试";

   [FlowParameter("EA 条件索引", Description = "从 1 开始，对应工位 EA 条件页签顺序。", DefaultValue = 1, Minimum = 1, Maximum = int.MaxValue, Order = 1)]
   public int Index { get; set; } = 1;

   /// <summary>
   /// 读取工位 EA 扫描/偏置/定点参数、系统设置并检查所需源表与采集设备配置状态。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var ea = data.Settings.GetEaCondition(Index);
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;
      var lineFreqHz = machine?.LineFrequencyHz ?? 50;

      var ldSource = context.TryFindSource(StationSourceRole.LdOutput);
      var eaSource = context.TryFindSource(StationSourceRole.EaOutput);
      var soaSource = context.TryFindSource(StationSourceRole.SoaOutput);
      var frontSource = context.TryFindSource(StationSourceRole.FrontMeasurement);
      var dmmBinding = context.TryFindDevice(StationDeviceKinds.DigitalMultimeter);

      context.Log(
          $"EA[{Index}] 参数：ScanEnabled={ea.ScanEnabled}, V={ea.StartVoltage}~{ea.EndVoltage} V (步进 {ea.StepVoltage} V), "
          + $"模式={ea.ScanMode}, LD偏置={ea.LdCurrent} mA, SOA偏置={ea.SoaBias.Mode}:{ea.SoaBias.Value?.ToString("G") ?? "无"}, "
          + $"EA电流量程={ea.CurrentRangeSelection?.DisplayText ?? "自动"}, 定点数={ea.Points.Count}, 市电={lineFreqHz} Hz。");
      context.Log(
          $"EA[{Index}] 设备检查：EA={(eaSource is { } e ? $"{e.Key}#CH{e.Channel}" : "未配置(示例: Role=EaOutput -> smu1#CH2)")}，"
          + $"LD={(ldSource is { } l ? $"{l.Key}#CH{l.Channel}" : "未配置(示例: Role=LdOutput -> smu1#CH1)")}，"
          + $"SOA={(soaSource is { } s ? $"{s.Key}#CH{s.Channel}" : "未配置(可选 Role=SoaOutput)")}，"
          + $"前光={(frontSource is { } f ? $"{f.Key}#CH{f.Channel}" : dmmBinding is not null ? dmmBinding.Key : "未配置(示例: Role=FrontMeasurement 或 DMM)")}。");
   }

   /// <summary>
   /// 实机接入示例：合并申请 EA/LD/SOA 源表与可选采集通道，先加 LD/SOA 直流偏置再执行 EA 电压扫描并安全关断。
   /// </summary>
   private async Task RunWithRealHardwareExampleAsync(
       IProcessContext context,
       OperationRunData data,
       EaCondition ea,
       int lineFrequencyHz,
       CancellationToken cancellationToken)
   {
      var eaBind = context.TryFindSource(StationSourceRole.EaOutput) ?? ("smu1", 2);
      var ldBind = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
      var soaBind = ea.SoaBias.Mode != BiasMode.Off ? context.TryFindSource(StationSourceRole.SoaOutput) : null;

      var rangeRequests = new List<SourceRangeRequest>();
      if (ea.CurrentRangeSelection.TryToRangeRequest(SourceRangeRole.Current) is { } eaRange)
         rangeRequests.Add(eaRange);

      var requests = new[] { eaBind.Key, ldBind.Key, soaBind?.Key }
          .OfType<string>()
          .Distinct(StringComparer.Ordinal)
          .Select(key => new StationDeviceRequest(StationDeviceKinds.SourceMeter, key)
          {
             Ranges = string.Equals(key, eaBind.Key, StringComparison.Ordinal) ? rangeRequests : []
          })
          .ToArray();

      using var lease = await hardware.AcquireAsync(context, requests, cancellationToken).ConfigureAwait(false);
      var eaSweep = lease.GetSourceMeter(eaBind.Key).Channel(eaBind.Channel) as ISmuSweepChannel
          ?? throw new NotSupportedException($"通道 {eaBind.Key}#{eaBind.Channel} 不支持电压扫描。");
      var ldChannel = lease.GetSourceMeter(ldBind.Key).Channel(ldBind.Channel) as IDcSourceChannel
          ?? throw new NotSupportedException($"通道 {ldBind.Key}#{ldBind.Channel} 不支持直流输出。");
      var soaChannel = soaBind is { } sb ? lease.GetSourceMeter(sb.Key).Channel(sb.Channel) as IDcSourceChannel : null;

      try
      {
         ldChannel.EnableOutput(ea.LdCurrent / 1000.0, new SmuSourceSettings(SourceMode.Current, 5.0), cancellationToken);
         if (soaChannel is not null && ea.SoaBias.Value is { } soaVal)
         {
            var mode = ea.SoaBias.Mode == BiasMode.Current ? SourceMode.Current : SourceMode.Voltage;
            soaChannel.EnableOutput(mode == SourceMode.Current ? soaVal / 1000.0 : soaVal,
                new SmuSourceSettings(mode, mode == SourceMode.Current ? 5.0 : 0.5), cancellationToken);
         }

         if (ea.ScanEnabled)
         {
            var pointCount = Math.Clamp((int)Math.Floor(Math.Abs((ea.EndVoltage - ea.StartVoltage) / ea.StepVoltage)) + 1, 2, 100_000);
            var periodUs = ea.IsPulse ? ea.PulsePeriod : ea.ContinuousPeriod;
            var sweep = new SmuSweepSettings(
                new SmuSourceSettings(SourceMode.Voltage, 0.1),
                ea.StartVoltage,
                ea.EndVoltage,
                pointCount,
                StationExtension.FromMicroseconds(periodUs))
            {
               PulseWidth = ea.IsPulse ? StationExtension.FromMicroseconds(ea.PulseWidth) : null,
               Measurement = new SmuMeasurementSettings
               {
                  Nplc = Math.Clamp(ea.IntegrationTime / 1e6 * lineFrequencyHz, 0.001, 25),
                  Delay = StationExtension.FromMicroseconds(ea.SamplingDelay)
               }
            };
            var points = eaSweep.RunSweep(sweep, new CommandOptions { Timeout = TimeSpan.FromSeconds(30), CancellationToken = cancellationToken });
            context.Log($"EA 扫描完成，共采集 {points.Count} 点（前端系数 {data.Settings.Calibration.FrontCoefficient:G4}）。");
         }
      }
      finally
      {
         soaChannel?.DisableOutput();
         ldChannel.DisableOutput();
      }
   }
}
