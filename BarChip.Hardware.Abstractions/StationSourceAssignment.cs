namespace BarChip.Hardware.Abstractions;

public enum StationSourceRole
{
    LdOutput,
    EaOutput,
    FrontMeasurement,
    BackMeasurement,
    DivergenceMeasurement,
    SoaOutput
}

/// <summary>工位用途对应的设备绑定和物理通道序号，从 1 开始。</summary>
public sealed record StationSourceAssignment(StationSourceRole Role, Guid BindingId, int? Channel);

public static class StationSourceAssignments
{
    /// <summary>从工位配置或运行快照取得源表绑定和通道，供调用方传入仪表接口。</summary>
    public static (StationDeviceBinding Binding, int Channel)? FindSource(
        this IStationHardwareBindings station, StationSourceRole role)
    {
        var assignment = station.SourceAssignments.SingleOrDefault(item => item.Role == role);
        if (assignment?.Channel is not int channel || channel < 1) return null;
        var binding = station.DeviceBindings.SingleOrDefault(item =>
            item.Id == assignment.BindingId && item.Kind == StationDeviceKinds.SourceMeter);
        return binding is null ? null : (binding, channel);
    }
}
