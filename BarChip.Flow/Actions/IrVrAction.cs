using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Extensions;
using BarChip.Flow.Measurements;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.irvr", "IRVR测试", Display = "IRVR测试", SupportsScript = true, Icon = "IrVr", Availability = FlowActionAvailability.Demonstration)]
public class IrVrAction(IStationHardware hardware) : BaseAction
{
   /// <summary>名称。</summary>
   public override string Name => "irvr测试";

   /// <summary>
   /// 读取工位 IRVR 扫描条件、公共电压范围与源表绑定状态，并生成反向电流演示曲线。
   /// </summary>
   public override async Task ExecuteAsync(
      IProcessContext context,
      CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();

      // 1. 读取 IRVR 工位条件与系统级公共/机台参数
      var irVr = data.Settings.IrVrCondition;
      var common = context.TryGetCommonSettings<ITestPlanSettings>()?.CommonTestSettings;
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;
      var lineFreqHz = machine?.LineFrequencyHz ?? 50;

      // 2. 检查源表绑定（优先读取 LdOutput 用途；未配置则按示例 Key "smu1" 提示）
      var ldSource = context.TryFindSource(StationSourceRole.LdOutput);
      var fallbackSmu = context.TryFindDevice(StationDeviceKinds.SourceMeter);
      context.Log(
          $"IRVR 参数：IrScan=({irVr.IrScan.Enabled}: {irVr.IrScan.Start}~{irVr.IrScan.End} V, 步进 {irVr.IrScan.Step} V), "
          + $"VrScan=({irVr.VrScan.Enabled}: {irVr.VrScan.Start}~{irVr.VrScan.End} μA, 步进 {irVr.VrScan.Step} μA), "
          + $"定点数={irVr.Points.Count}, 公共电压范围={common?.ChipVoltageMinimum ?? 0.5}~{common?.ChipVoltageMaximum ?? 3} V, 市电={lineFreqHz} Hz。");
      context.Log(
          $"IRVR 设备检查：LD源表={(ldSource is { } ld ? $"{ld.Key}#CH{ld.Channel}" : fallbackSmu is not null ? $"仅绑定 {fallbackSmu.Key}（未分配 LdOutput 用途）" : "未配置(示例: Role=LdOutput 或 Key=smu1)")}。");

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

   /// <summary>
   /// 实机接入示例：演示按 <see cref="StationSourceRole.LdOutput"/>（或示例 Key <c>smu1</c>）申请源表通道，
   /// 按 <see cref="IrVrCondition"/> 执行 Ir/Vr 扫描和定点暗电流/反向击穿电压测试。
   /// </summary>
   private async Task RunWithRealHardwareExampleAsync(
       IProcessContext context,
       OperationRunData data,
       IrVrCondition irVr,
       int lineFrequencyHz,
       CancellationToken cancellationToken)
   {
      var (key, channelNumber) = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);

      // 根据扫描条件构造冻结档位校验请求（如果工位已配置档位，则由硬件服务校验是否已验证）
      var rangeRequests = new[]
      {
          irVr.IrScan.CurrentRange.TryToRangeRequest(SourceRangeRole.Current),
          irVr.VrScan.VoltageRange.TryToRangeRequest(SourceRangeRole.Voltage)
      }.OfType<SourceRangeRequest>().DistinctBy(r => r.Role).ToArray();

      using var lease = await hardware.AcquireAsync(
          context,
          [new StationDeviceRequest(StationDeviceKinds.SourceMeter, key) { Ranges = rangeRequests }],
          cancellationToken).ConfigureAwait(false);

      var channel = lease.GetSourceMeter(key).Channel(channelNumber);
      var sweepChannel = channel as ISmuSweepChannel
          ?? throw new NotSupportedException($"源表 {key}#{channelNumber} 不支持硬件扫描。");

      if (irVr.IrScan.Enabled)
      {
         var scan = irVr.IrScan;
         var pointCount = Math.Clamp((int)Math.Floor(Math.Abs((scan.End - scan.Start) / scan.Step)) + 1, 2, 100_000);
         var settings = new SmuSweepSettings(
             new SmuSourceSettings(SourceMode.Voltage, ComplianceLimit: 0.01)
             {
                SourceRange = scan.VoltageRange?.Value
             },
             Start: scan.Start,
             End: scan.End,
             PointCount: pointCount,
             PointInterval: StationExtension.FromMicroseconds(Math.Max(scan.Interval, 100)))
         {
            Measurement = new SmuMeasurementSettings
            {
               Nplc = Math.Clamp(scan.Integration / 1e6 * lineFrequencyHz, 0.001, 25),
               Delay = StationExtension.FromMicroseconds(scan.Sampling),
               CurrentRangeAmps = scan.CurrentRange is { } cur ? cur.Value / 1000.0 : null
            }
         };

         var irPoints = sweepChannel.RunSweep(settings, new CommandOptions { CancellationToken = cancellationToken });
         var voltages = irPoints.Select(p => p.Reading.VoltageVolts).ToArray();
         var currentsMicroAmps = irPoints.Select(p => p.Reading.CurrentAmps * 1e6).ToArray();
         data.AppendCurrentCurvePoints(OperationCurveSources.ReverseCurrent, voltages, currentsMicroAmps, "反向电流 (μA)");
      }

      // 定点测量示例：Ir 定点传 V 测 μA；Vr 定点传 μA（换算为 A）测 V
      foreach (var point in irVr.Points)
      {
         cancellationToken.ThrowIfCancellationRequested();
         if (point.Type == IrVrTestType.Ir)
         {
            var darkAmps = SourceMeterMeasurements.MeasureDarkCurrent(channel, biasVolts: point.Value, currentLimitAmps: 0.001, cancellationToken);
            context.Log($"IR 定点 {point.Name} ({point.Value} V) = {darkAmps * 1e6:F4} μA");
         }
         else
         {
            var reading = SourceMeterMeasurements.Measure(
                channel,
                level: point.Value / 1e6,
                new SmuSourceSettings(SourceMode.Current, ComplianceLimit: 50.0),
                cancellationToken: cancellationToken);
            context.Log($"VR 定点 {point.Name} ({point.Value} μA) = {reading.VoltageVolts:F4} V");
         }
      }
   }
}
