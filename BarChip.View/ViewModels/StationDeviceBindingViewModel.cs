using BarChip.View.Services.Devices;
using System.Collections.ObjectModel;
using System.ComponentModel;
using BarChip.Hardware.Abstractions;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public sealed class StationDeviceBindingViewModel : Share.Localization.LocalizedBindableBase, IDisposable
{
    private readonly StationDeviceGroupViewModel _group;
    private Guid _deviceId;
    private bool _updating;
    /// <summary>
    /// 初始化 StationDeviceBindingViewModel 实例。
    /// </summary>
    /// <param name="group">分组。</param>
    /// <param name="binding">数据或设备绑定。</param>
    /// <param name="hardware">硬件访问服务。</param>
    public StationDeviceBindingViewModel(StationDeviceGroupViewModel group, StationDeviceBinding binding, HardwareService hardware)
    {
        _group = group; Id = binding.Id; Key = OriginalKey = binding.Key ?? ""; Alias = binding.Alias ?? ""; _deviceId = binding.DeviceId;
        Picker = new(hardware, group.Kind); Picker.Select(binding.DeviceId);
        Picker.PropertyChanged += PickerChanged;
        RemoveCommand = new RelayCommand(() => group.Remove(this));
        ReplaceCommand = new RelayCommand(() => IsReplacing = !IsReplacing);
        ReplaceDeviceCommand = new RelayCommand<HardwareReferenceViewModel>(device =>
        {
            if (device?.Id is { } id && AvailableDevices.Any(candidate => candidate.Id == id)) Picker.Select(id);
        });
    }
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public Guid Id { get; }
    /// <summary>
    /// 设备配置标识。
    /// </summary>
    public Guid DeviceId => _deviceId;
    /// <summary>
    /// 编辑前的稳定键。
    /// </summary>
    public string OriginalKey { get; internal set; }
    /// <summary>
    /// 工位内部访问设备的稳定绑定键。
    /// </summary>
    public string Key { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 用户自定义别名。
    /// </summary>
    public string Alias { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 选择器。
    /// </summary>
    public HardwarePickerViewModel Picker { get; }
    /// <summary>
    /// 是否正在替换现有选择。
    /// </summary>
    public bool IsReplacing { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 移除选中项命令。
    /// </summary>
    public IRelayCommand RemoveCommand { get; }
    /// <summary>
    /// 替换当前选择命令。
    /// </summary>
    public IRelayCommand ReplaceCommand { get; }
    public IRelayCommand<HardwareReferenceViewModel> ReplaceDeviceCommand { get; }
    public ObservableCollection<HardwareReferenceViewModel> AvailableDevices { get; } = new();
    internal void RefreshAvailableDevices(IEnumerable<HardwareReferenceViewModel> devices)
    {
        AvailableDevices.Clear();
        foreach (var device in devices) AvailableDevices.Add(device);
    }
    /// <summary>
    /// 将界面中的设备选择转换为工位绑定配置。
    /// </summary>
    /// <returns>工位设备绑定配置。</returns>
    public StationDeviceBinding ToBinding() => new(Id, Key.Trim(), Alias.Trim(), _group.DeviceKind, _deviceId);
    /// <summary>
    /// 将设备选择器的变化同步到工位绑定。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void PickerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Picker.Selected) || _updating || Picker.Selected.Id == _deviceId) return;
        if (Picker.Selected.Id is not { } id || _group.Owner.AllBindings.Any(b => b != this && b.DeviceId == id))
        {
            _group.Owner.ReportError(Language.LangService.Instance.GetValue("UiSelectADeviceOfTheSameTypeThatIs"));
            _updating = true; try { Picker.Select(_deviceId); } finally { _updating = false; }
            return;
        }
        _deviceId = id; RaisePropertyChanged(nameof(DeviceId)); _group.RefreshSelections();
        _group.Owner.ReportError("");
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() { Picker.PropertyChanged -= PickerChanged; Picker.Dispose(); }
}
