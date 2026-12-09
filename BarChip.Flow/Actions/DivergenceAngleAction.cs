using BarChip.Common.Models.Conditions;
using BarChip.Flow.Extensions;
using BarChip.Flow.Measurements;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;

namespace BarChip.Flow.Actions;

[FlowAction(ActionId, ActionName, Display = ActionName, Availability = FlowActionAvailability.Demonstration, SupportsScript = true, Icon = "Angle")]
public class DivergenceAngleAction(IStationHardware hardware) : BaseAction
{
   public const string ActionId = "divergence-angle";
   private const string ActionName = "发散角测试";
   public override string Name => ActionName;

   /// <summary>
   /// 读取工位发散角测试条件、上游 Ith 与所需源表/旋转运控配置状态并记录示例日志。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var div = data.Settings.DivergenceCondition;

      // 1. 若配置为相对 Ith 偏移电流，读取同一颗 Chip 上游 LIV 节点测得的 Ith
      var latestIth = data.Result.LivResults.LastOrDefault()?.Ith;
      var targetCurrentMa = div.UseIthOffset && latestIth is { } ithMa
          ? ithMa + div.LdCurrent
          : div.LdCurrent;

      // 2. 检查源表（LD输出、发散角探测）与运动控制器（旋转台）绑定状态
      var ldSource = context.TryFindSource(StationSourceRole.LdOutput);
      var divMeasure = context.TryFindSource(StationSourceRole.DivergenceMeasurement);
      var motionBinding = context.TryFindDevice(StationDeviceKinds.MotionController);

      context.Log(
          $"发散角参数：Enabled={div.Enabled}, 角度={div.StartAngle}~{div.EndAngle}°, 阈值={div.PeakPowerRatio}%, "
          + $"平滑点数={div.MovingAveragePoints}, 时序={div.TimingMode}, 目标电流={targetCurrentMa:F2} mA (UseIthOffset={div.UseIthOffset}, Ith={(latestIth?.ToString("F2") ?? "无")}), "
          + $"功率档位={div.PowerRange?.DisplayText ?? "自动"}。");
      context.Log(
          $"发散角设备检查：LD={(ldSource is { } ld ? $"{ld.Key}#CH{ld.Channel}" : "未配置(示例: Role=LdOutput -> smu1#CH1)")}，"
          + $"远场探测={(divMeasure is { } dm ? $"{dm.Key}#CH{dm.Channel}" : "未配置(示例: Role=DivergenceMeasurement -> smu1#CH2)")}，"
          + $"旋转台运控={(motionBinding is not null ? motionBinding.Key : "未配置(示例: Key=motion1)")}。");
   }

   /// <summary>
   /// 实机接入示例：一次申请源表（LD 加电与发散角 PD 采样）和旋转台运控客户端，保持发光期间步进扫描角度。
   /// </summary>
   private async Task RunWithRealHardwareExampleAsync(
       IProcessContext context,
       DivergenceCondition div,
       double targetCurrentMa,
       CancellationToken cancellationToken)
   {
      if (!div.Enabled) return;

      var ldBind = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
      var pdBind = context.TryFindSource(StationSourceRole.DivergenceMeasurement) ?? ("smu1", 2);
      var motionKey = context.TryFindDevice(StationDeviceKinds.MotionController)?.Key ?? StationDeviceKeys.MotionController;

      var rangeRequests = div.PowerRange.TryToRangeRequest(SourceRangeRole.Power) is { } pwrRange
          ? new[] { pwrRange }
          : Array.Empty<SourceRangeRequest>();

      var requests = new List<StationDeviceRequest>();
      foreach (var key in new[] { ldBind.Key, pdBind.Key }.Distinct(StringComparer.Ordinal))
      {
         requests.Add(new StationDeviceRequest(StationDeviceKinds.SourceMeter, key)
         {
            Ranges = string.Equals(key, pdBind.Key, StringComparison.Ordinal) ? rangeRequests : []
         });
      }
      requests.Add(new StationDeviceRequest(StationDeviceKinds.MotionController, motionKey));

      using var lease = await hardware.AcquireAsync(context, requests, cancellationToken).ConfigureAwait(false);
      var ldChannel = lease.GetSourceMeter(ldBind.Key).Channel(ldBind.Channel) as IDcSourceChannel
          ?? throw new NotSupportedException($"通道 {ldBind.Key}#{ldBind.Channel} 不支持直流输出。");
      var pdChannel = lease.GetSourceMeter(pdBind.Key).Channel(pdBind.Channel) as ISmuPointMeasurementChannel
          ?? throw new NotSupportedException($"通道 {pdBind.Key}#{pdBind.Channel} 不支持点测。");
      var motionClient = lease.GetMotionController(motionKey);

      await SourceMeterMeasurements.WithDcOutputAsync(
          ldChannel,
          level: targetCurrentMa / 1000.0,
          new SmuSourceSettings(SourceMode.Current, 5.0),
          async ct =>
          {
             // 示例：按现场协议向旋转台发送角度步进命令，并在每步读取远场探测器光电流
             // var moveResp = await motionClient.SendAndWaitAsync<MoveRequest, MoveResponse>(..., TimeSpan.FromSeconds(5), ct);
             _ = motionClient.IsConnected;
             var reading = pdChannel.Measure(new SmuMeasurementSettings
             {
                CurrentRangeAmps = div.PowerRange is { } r ? r.Value / 1000.0 : null
             });
             context.Log($"发散角单点远场采样示例：I_pd={reading.CurrentAmps:G4} A");
             await Task.CompletedTask;
             return 0;
          },
          cancellationToken).ConfigureAwait(false);
   }
}
