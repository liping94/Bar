using BarChip.Hardware.Abstractions;
using BarChip.Switches.Interfaces;
using FlowEngine;
using Instrument.Interfaces;
using Spectrometer.Interfaces;
using TcpCommunication;

namespace BarChip.Flow.Extensions;

/// <summary>按工位用途或设备 Key 申请设备，复用现有的独占租约。</summary>
public static class StationHardwareExtensions
{
   extension(IStationHardware hardware)
   {
      /// <summary>按 Key 申请一台源表。</summary>
      public Task<StationDeviceLease<ISourceMeter>> AcquireSourceMeterAsync(
         IProcessContext context, string key, CancellationToken cancellationToken)
          => AcquireDeviceAsync(hardware, context, StationDeviceKinds.SourceMeter, key,
              static (lease, deviceKey) => lease.GetSourceMeter(deviceKey), cancellationToken);

      /// <summary>按工位用途取得物理通道，租约持有整台源表的使用权。</summary>
      public Task<StationDeviceLease<ISmuChannel>> AcquireSourceChannelAsync(
         IProcessContext context, StationSourceRole role, CancellationToken cancellationToken)
      {
         var (key, channelNumber) = context.FindSource(role);
         return AcquireDeviceAsync(hardware, context, StationDeviceKinds.SourceMeter, key,
            (lease, deviceKey) => GetSourceChannel(lease.GetSourceMeter(deviceKey), deviceKey, role, channelNumber),
            cancellationToken);
      }

      /// <summary>按 Key 申请一台光谱仪。</summary>
      public Task<StationDeviceLease<ISpectrometer>> AcquireSpectrometerAsync(
          IProcessContext context, string key, CancellationToken cancellationToken)
          => AcquireDeviceAsync(hardware, context, StationDeviceKinds.Spectrometer, key,
              static (lease, deviceKey) => lease.GetSpectrometer(deviceKey), cancellationToken);

      /// <summary>按 Key 申请一台运动控制器。</summary>
      public Task<StationDeviceLease<ITcpCommunicationClient>> AcquireMotionControllerAsync(
          IProcessContext context, string key, CancellationToken cancellationToken)
          => AcquireDeviceAsync(hardware, context, StationDeviceKinds.MotionController, key,
              static (lease, deviceKey) => lease.GetMotionController(deviceKey), cancellationToken);

      /// <summary>按 Key 申请一台光开关。</summary>
      public Task<StationDeviceLease<IOpticalSwitch>> AcquireOpticalSwitchAsync(
         IProcessContext context, string key, CancellationToken cancellationToken)
          => AcquireDeviceAsync(hardware, context, StationDeviceKinds.OpticalSwitch, key,
              static (lease, deviceKey) => lease.GetOpticalSwitch(deviceKey), cancellationToken);

      /// <summary>按 Key 申请一台电开关。</summary>
      public Task<StationDeviceLease<IElectricalSwitch>> AcquireElectricalSwitchAsync(
         IProcessContext context, string key, CancellationToken cancellationToken)
          => AcquireDeviceAsync(hardware, context, StationDeviceKinds.ElectricalSwitch, key,
              static (lease, deviceKey) => lease.GetElectricalSwitch(deviceKey), cancellationToken);

      /// <summary>一次申请本次操作需要的全部设备，返回共同持有这些设备的租约。</summary>
      public Task<IStationDevicesLease> AcquireDevicesAsync(
        IProcessContext context, CancellationToken cancellationToken,
          params (StationDeviceKinds Kind, string Key)[] devices)
          => hardware.AcquireAsync(context,
             [.. devices.Select(device => new StationDeviceRequest(device.Kind, device.Key))], cancellationToken);

      private async Task<StationDeviceLease<TDevice>> AcquireDeviceAsync<TDevice>(
          IProcessContext context, StationDeviceKinds kind, string key,
          Func<IStationDevicesLease, string, TDevice> getDevice, CancellationToken cancellationToken)
      {
         var lease = await hardware.AcquireAsync(context, [new StationDeviceRequest(kind, key)],
             cancellationToken).ConfigureAwait(false);
         try
         {
            return new StationDeviceLease<TDevice>(lease, getDevice(lease, key));
         }
         catch
         {
            // 驱动取用失败时，调用方尚未拿到租约，由这里释放占用。
            lease.Dispose();
            throw;
         }
      }
   }

   /// <summary>在源表占用期间执行指定通道上的操作，完成后归还源表并返回操作结果。</summary>
   public static async Task<TResult> WithSourceChannelAsync<TResult>(
      this IStationHardware hardware, IProcessContext context, StationSourceRole role,
      Func<ISmuChannel, CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(operation);
      using var lease = await hardware.AcquireSourceChannelAsync(context, role, cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      return await operation(lease.Device, cancellationToken);
   }

   /// <summary>从已有租约中按工位用途取通道，并检查调用所需的能力。</summary>
   public static TChannel GetSourceChannel<TChannel>(
      this IStationDevicesLease lease, IProcessContext context, StationSourceRole role)
      where TChannel : class, ISmuChannel
   {
      var (key, channelNumber) = context.FindSource(role);
      var channel = GetSourceChannel(lease.GetSourceMeter(key), key, role, channelNumber);
      return channel as TChannel
         ?? throw new NotSupportedException($"源表 {key} 的第 {channelNumber} 个通道不支持 {role} 所需的 {typeof(TChannel).Name}。");
   }

   private static ISmuChannel GetSourceChannel(
      ISourceMeter meter, string key, StationSourceRole role, int channelNumber)
   {
      try { return meter.Channel(channelNumber); }
      catch (KeyNotFoundException error)
      {
         throw new InvalidOperationException($"源表 {key} 没有 {role} 用途配置的第 {channelNumber} 个驱动通道。", error);
      }
   }
}

/// <summary>单台设备的独占租约。设备或通道接口仅在租约作用域内使用。</summary>
public sealed class StationDeviceLease<TDevice> : IDisposable
{
   private readonly TDevice _device;
   private IStationDevicesLease? _lease;

   internal StationDeviceLease(IStationDevicesLease lease, TDevice device)
   {
      _lease = lease;
      _device = device;
   }

   /// <summary>获取本次租用的设备或通道接口。</summary>
   public TDevice Device => _lease is null
       ? throw new ObjectDisposedException(nameof(StationDeviceLease<TDevice>))
       : _device;

   /// <summary>释放设备占用，共享连接由硬件服务管理。</summary>
   public void Dispose() => Interlocked.Exchange(ref _lease, null)?.Dispose();
}
