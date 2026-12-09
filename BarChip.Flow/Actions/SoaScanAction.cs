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

[FlowAction(ActionId, ActionName, Display = ActionName, SupportsScript = true, Icon = "Soa", Availability = FlowActionAvailability.Demonstration)]
public class SoaScanAction(IStationHardware hardware) : BaseAction
{
   public const string ActionId = "soa.built-in";
   private const string ActionName = "Soa测试";
   public override string Name => ActionName;

   [FlowParameter("SOA 条件索引", Description = "从 1 开始，对应工位 SOA 条件页签顺序。", DefaultValue = 1, Minimum = 1, Maximum = int.MaxValue, Order = 1)]
   public int Index { get; set; } = 1;

   /// <summary>
   /// 读取工位 SOA 扫描/计算/偏置参数、机台配置及硬件绑定状态并输出日志。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var soa = data.Settings.GetSoaCondition(Index);
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;
      var lineFreqHz = machine?.LineFrequencyHz ?? 50;

      var soaSource = context.TryFindSource(StationSourceRole.SoaOutput);
      var ldSource = context.TryFindSource(StationSourceRole.LdOutput);
      var eaSource = context.TryFindSource(StationSourceRole.EaOutput);
      var frontSource = context.TryFindSource(StationSourceRole.FrontMeasurement);

      context.Log(
          $"SOA[{Index}] 参数：Enabled={soa.Enabled}, I={soa.StartCurrent}~{soa.EndCurrent} mA (步进 {soa.StepCurrent} mA), "
          + $"时序={soa.TimingMode}, LD偏置={soa.LdCurrent} mA, EA偏置={soa.EaBias.Mode}:{soa.EaBias.Value?.ToString("G") ?? "无"}, "
          + $"线性度={soa.Linearity.Algorithm}, 扭折={soa.Kink.Algorithm}, 电阻={soa.Resistance.Algorithm}, 定点数={soa.PointCount}, 市电={lineFreqHz} Hz。");
      context.Log(
          $"SOA[{Index}] 设备检查：SOA={(soaSource is { } s ? $"{s.Key}#CH{s.Channel}" : "未配置(示例: Role=SoaOutput -> smu1#CH1)")}，"
          + $"LD={(ldSource is { } l ? $"{l.Key}#CH{l.Channel}" : "未配置(示例: Role=LdOutput)")}，"
          + $"EA={(eaSource is { } e ? $"{e.Key}#CH{e.Channel}" : "未配置(可选 Role=EaOutput)")}，"
          + $"前光={(frontSource is { } f ? $"{f.Key}#CH{f.Channel}" : "未配置(示例: Role=FrontMeasurement)")}。");
   }

   /// <summary>
   /// 实机接入示例：一次申请 SOA/LD/EA 源表，按 SOA 条件加偏置与电流扫描后安全关断输出。
   /// </summary>
   private async Task RunWithRealHardwareExampleAsync(
       IProcessContext context,
       SoaCondition soa,
       CancellationToken cancellationToken)
   {
      var soaBind = context.TryFindSource(StationSourceRole.SoaOutput) ?? ("smu1", 1);
      var ldBind = soa.LdCurrent is > 0 ? context.TryFindSource(StationSourceRole.LdOutput) : null;
      var eaBind = soa.EaBias.Mode != BiasMode.Off ? context.TryFindSource(StationSourceRole.EaOutput) : null;

      var rangeRequests = soa.CurrentRange.TryToRangeRequest(SourceRangeRole.Current) is { } curRange
          ? new[] { curRange }
          : Array.Empty<SourceRangeRequest>();

      var requests = new[] { soaBind.Key, ldBind?.Key, eaBind?.Key }
          .OfType<string>()
          .Distinct(StringComparer.Ordinal)
          .Select(key => new StationDeviceRequest(StationDeviceKinds.SourceMeter, key)
          {
             Ranges = string.Equals(key, soaBind.Key, StringComparison.Ordinal) ? rangeRequests : []
          })
          .ToArray();

      using var lease = await hardware.AcquireAsync(context, requests, cancellationToken).ConfigureAwait(false);
      var soaSweep = lease.GetSourceMeter(soaBind.Key).Channel(soaBind.Channel) as ISmuSweepChannel
          ?? throw new NotSupportedException($"通道 {soaBind.Key}#{soaBind.Channel} 不支持电流扫描。");
      var ldChannel = ldBind is { } lb ? lease.GetSourceMeter(lb.Key).Channel(lb.Channel) as IDcSourceChannel : null;
      var eaChannel = eaBind is { } eb ? lease.GetSourceMeter(eb.Key).Channel(eb.Channel) as IDcSourceChannel : null;

      try
      {
         if (ldChannel is not null && soa.LdCurrent is { } ldMa and > 0)
            ldChannel.EnableOutput(ldMa / 1000.0, new SmuSourceSettings(SourceMode.Current, 5.0), cancellationToken);
         if (eaChannel is not null && soa.EaBias.Value is { } eaVal)
         {
            var mode = soa.EaBias.Mode == BiasMode.Current ? SourceMode.Current : SourceMode.Voltage;
            eaChannel.EnableOutput(mode == SourceMode.Current ? eaVal / 1000.0 : eaVal,
                new SmuSourceSettings(mode, 0.2), cancellationToken);
         }

         if (soa.Enabled && soa.StartCurrent is { } startMa && soa.EndCurrent is { } endMa && soa.StepCurrent is { } stepMa and > 0)
         {
            var pointCount = Math.Clamp((int)Math.Floor((endMa - startMa) / stepMa) + 1, 2, 100_000);
            var periodUs = soa.TimingMode == LivTimingMode.Pulse ? (soa.PulsePeriod ?? 2000) : (soa.ContinuousPeriod ?? 2000);
            var sweep = new SmuSweepSettings(
                new SmuSourceSettings(SourceMode.Current, 5.0) { SourceRange = soa.CurrentRange is { } r ? r.Value / 1000.0 : null },
                startMa / 1000.0,
                endMa / 1000.0,
                pointCount,
                StationExtension.FromMicroseconds(periodUs))
            {
               PulseWidth = soa.TimingMode == LivTimingMode.Pulse && soa.PulseWidth is { } pw ? StationExtension.FromMicroseconds(pw) : null
            };
            var points = soaSweep.RunSweep(sweep, new CommandOptions { Timeout = TimeSpan.FromSeconds(30), CancellationToken = cancellationToken });
            context.Log($"SOA 扫描完成，共采集 {points.Count} 点。");
         }
      }
      finally
      {
         eaChannel?.DisableOutput();
         ldChannel?.DisableOutput();
      }
   }
}
