using BarChip.Common.Models;
using BarChip.Flow.Extensions;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("builtin.monitor", "运控", Display = "运控", SupportsScript = true, Icon = "Monitor", Availability = FlowActionAvailability.Demonstration)]
public class MonitorAction(IStationHardware hardware) : BaseAction
{
   /// <summary>名称。</summary>
   public override string Name => "运控";

   /// <summary>指令。</summary>
   [FlowParameter("指令", DefaultValue = "", Description = "运控指令", Order = 1, Required = true)]
   public string? Command { get; set; }

   /// <summary>工位绑定的运控设备 Key。</summary>
   [FlowParameter("运控设备 Key", DefaultValue = StationDeviceKeys.MotionController, Description = "工位中绑定的运动控制器 Key，默认 motion1。", Order = 2)]
   public string DeviceKey { get; set; } = StationDeviceKeys.MotionController;

   /// <summary>
   /// 读取定位/打点/视觉识别相关的系统参数、检查运动控制器绑定状态并输出示例日志。
   /// </summary>
   public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
   {
      await context.WaitIfPausedAsync(cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      if (!Enable) return;

      var data = context.GetData<OperationRunData>();
      var common = context.TryGetCommonSettings<ITestPlanSettings>()?.CommonTestSettings;
      var machine = context.TryGetCommonSettings<IMachineTestConfiguration>()?.MachineTestSettings;

      var key = string.IsNullOrWhiteSpace(DeviceKey) ? StationDeviceKeys.MotionController : DeviceKey.Trim();
      var motionBinding = context.TryFindDevice(StationDeviceKinds.MotionController, key);

      context.Log(
          $"运控参数：指令=\"{Command}\", Bar={data.BarName}(槽位 {data.SlotNumber}) Chip #{data.ChipNumber}, "
          + $"Chip尺寸={common?.ChipCavityLength ?? 1000}×{common?.ChipWidth ?? 250} μm, 首颗偏移={common?.FirstChipMovePixels ?? 1525} px, "
          + $"NG打点={(common?.MarkNgChip == true ? $"{common.NgMarkOffset} μm" : "关闭")}, 视觉存在性检查={machine?.ChipExistsVisionEnabled ?? false}。");
      context.Log(
          $"运控设备检查：Key=\"{key}\" -> {(motionBinding is not null ? $"已绑定({motionBinding.Alias}, DeviceId={motionBinding.DeviceId})" : $"未配置(示例: 在工位绑定 Kind=MotionController, Key={key})")}。");
   }

   /// <summary>
   /// 实机接入示例：通过 <see cref="StationHardwareExtensions.AcquireMotionControllerAsync"/> 获取共享 TCP 运控客户端，
   /// 并按现场通讯协议发送指令和等待响应。
   /// </summary>
   private async Task SendMotionCommandExampleAsync(
       IProcessContext context,
       string key,
       string commandText,
       CancellationToken cancellationToken)
   {
      using var lease = await hardware.AcquireMotionControllerAsync(context, key, cancellationToken).ConfigureAwait(false);
      var client = lease.Device;

      // 现场协议模型由 TcpCommunication / 业务协议定义，此处以记录类型示意请求与响应：
      // var req = new MotionCommandRequest(commandText);
      // var resp = await client.SendAndWaitAsync<MotionCommandRequest, MotionCommandResponse>(
      //     req, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
      context.Log($"[实机示例] 已取得运控客户端({key})，连接状态={client.IsConnected}，待发指令=\"{commandText}\"。");
   }
}
