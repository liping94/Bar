using BarChip.Hardware.Abstractions;
using BarChip.View.Models;
using BarChip.View.Services;

namespace BarChip.View.ViewModels;

public sealed class StationDeviceSummaryViewModel : IDisposable
{
    public StationDeviceBinding Binding { get; }
    public HardwarePickerViewModel Picker { get; }
    public string Label => $"{Binding.Key} · {Binding.Alias}";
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
    public void Dispose() => Picker.Dispose();
}
