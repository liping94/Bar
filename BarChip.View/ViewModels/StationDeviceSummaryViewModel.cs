using BarChip.View.Services.Devices;
using BarChip.Hardware.Abstractions;
using BarChip.View.Models;

namespace BarChip.View.ViewModels;

public sealed class StationDeviceSummaryViewModel : IDisposable
{
    /// <summary>
    /// 数据或设备绑定。
    /// </summary>
    public StationDeviceBinding Binding { get; }
    /// <summary>
    /// 选择器。
    /// </summary>
    public HardwarePickerViewModel Picker { get; }
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label => $"{Binding.Key} · {Binding.Alias}";
    /// <summary>
    /// 初始化 StationDeviceSummaryViewModel 实例。
    /// </summary>
    /// <param name="binding">数据或设备绑定。</param>
    /// <param name="hardware">硬件访问服务。</param>
    public StationDeviceSummaryViewModel(StationDeviceBinding binding, HardwareService hardware)
    {
        Binding = binding;
        Picker = new(hardware, binding.Kind switch
        {
            StationDeviceKinds.SourceMeter => HardwareKind.SourceMeter,
            StationDeviceKinds.Spectrometer => HardwareKind.Spectrometer,
            _ => HardwareKind.MotionController
        });
        Picker.Select(binding.DeviceId);
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() => Picker.Dispose();
}
