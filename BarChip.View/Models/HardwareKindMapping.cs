using BarChip.Hardware.Abstractions;

namespace BarChip.View.Models;

internal static class HardwareKindMapping
{
    public static StationDeviceKinds ToStationKind(this HardwareKind kind) => kind switch
    {
        HardwareKind.SourceMeter => StationDeviceKinds.SourceMeter,
        HardwareKind.Spectrometer => StationDeviceKinds.Spectrometer,
        HardwareKind.MotionController => StationDeviceKinds.MotionController,
        HardwareKind.OpticalSwitch => StationDeviceKinds.OpticalSwitch,
        HardwareKind.ElectricalSwitch => StationDeviceKinds.ElectricalSwitch,
        HardwareKind.DigitalMultimeter => StationDeviceKinds.DigitalMultimeter,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "无效的设备类别。")
    };

    public static HardwareKind ToHardwareKind(this StationDeviceKinds kind) => kind switch
    {
        StationDeviceKinds.SourceMeter => HardwareKind.SourceMeter,
        StationDeviceKinds.Spectrometer => HardwareKind.Spectrometer,
        StationDeviceKinds.MotionController => HardwareKind.MotionController,
        StationDeviceKinds.OpticalSwitch => HardwareKind.OpticalSwitch,
        StationDeviceKinds.ElectricalSwitch => HardwareKind.ElectricalSwitch,
        StationDeviceKinds.DigitalMultimeter => HardwareKind.DigitalMultimeter,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "无效的设备类别。")
    };

    public static bool UsesModelCatalog(this HardwareKind kind)
        => kind is HardwareKind.SourceMeter or HardwareKind.Spectrometer or HardwareKind.OpticalSwitch
            or HardwareKind.ElectricalSwitch or HardwareKind.DigitalMultimeter;
}
