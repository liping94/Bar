namespace BarChip.View.ViewModels;

public sealed class StationDeviceChoiceViewModel : Share.Localization.LocalizedBindableBase
{
    private readonly StationDeviceGroupViewModel _group;
    /// <summary>
    /// 设备配置。
    /// </summary>
    public HardwareReferenceViewModel Device { get; }
    /// <summary>
    /// 初始化 StationDeviceChoiceViewModel 实例。
    /// </summary>
    /// <param name="group">分组。</param>
    /// <param name="device">设备配置。</param>
    public StationDeviceChoiceViewModel(StationDeviceGroupViewModel group, HardwareReferenceViewModel device) { _group = group; Device = device; }
    /// <summary>
    /// 是否选中。
    /// </summary>
    public bool IsSelected
    {
        get => _group.Bindings.Any(b => b.DeviceId == Device.Id);
        set { if (value != IsSelected) _group.Toggle(this, value); RaisePropertyChanged(); }
    }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    internal void Refresh() => RaisePropertyChanged(nameof(IsSelected));
}
