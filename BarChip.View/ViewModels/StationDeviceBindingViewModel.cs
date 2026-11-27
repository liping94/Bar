using BarChip.View.Services.Devices;
using System.ComponentModel;
using System.Globalization;
using BarChip.Hardware.Abstractions;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public sealed class StationDeviceBindingViewModel : Share.Localization.LocalizedBindableBase, IDataErrorInfo, IDisposable
{
    private readonly StationDeviceGroupViewModel _group;
    private readonly IRelayCommand<HardwareReferenceViewModel> _replaceDeviceCommand;
    private Guid _deviceId;
    private bool _updating;
    private StationDeviceCandidatesViewModel? _replacementCandidates;
    /// <summary>
    /// 初始化 StationDeviceBindingViewModel 实例。
    /// </summary>
    /// <param name="group">分组。</param>
    /// <param name="binding">数据或设备绑定。</param>
    /// <param name="hardware">硬件访问服务。</param>
    public StationDeviceBindingViewModel(StationDeviceGroupViewModel group, StationDeviceBinding binding, HardwareService hardware)
    {
        _group = group; Id = binding.Id; Key = OriginalKey = binding.Key ?? ""; Alias = binding.Alias ?? ""; _deviceId = binding.DeviceId;
        OpticalPortText = binding.OpticalPort?.ToString(CultureInfo.InvariantCulture) ?? "";
        ElectricalRoute = binding.ElectricalRoute ?? "";
        Picker = new(hardware, group.Kind); Picker.Select(binding.DeviceId);
        Picker.PropertyChanged += PickerChanged;
        RemoveCommand = new RelayCommand(() => group.Remove(this));
        ReplaceCommand = new RelayCommand(() => IsReplacing = !IsReplacing);
        _replaceDeviceCommand = new RelayCommand<HardwareReferenceViewModel>(device =>
        {
            if (device?.Id is not { } id || !_group.AvailableDevices.Any(candidate => candidate.Id == id)) return;
            Picker.Select(id);
            if (DeviceId == id) IsReplacing = false;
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
    public bool IsOpticalSwitch => _group.DeviceKind == StationDeviceKinds.OpticalSwitch;
    public bool IsElectricalSwitch => _group.DeviceKind == StationDeviceKinds.ElectricalSwitch;

    public string OpticalPortText { get; set => SetProperty(ref field, value); }
    public string ElectricalRoute { get; set => SetProperty(ref field, value); }

    private int? OpticalPort => int.TryParse(OpticalPortText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port)
        ? port : null;

    internal string RouteError => IsOpticalSwitch ? OpticalPortError : IsElectricalSwitch ? ElectricalRouteError : "";
    private string OpticalPortError => !string.IsNullOrWhiteSpace(OpticalPortText) && OpticalPort is null
        ? Language.LangService.Instance.GetValue("UiInvalidOpticalSwitchPort") : "";
    private string ElectricalRouteError => ElectricalRoute.Length > 64 || ElectricalRoute.Any(char.IsControl)
        ? Language.LangService.Instance.GetValue("UiInvalidElectricalSwitchRoute") : "";

    string IDataErrorInfo.Error => RouteError;
    string IDataErrorInfo.this[string propertyName] => propertyName switch
    {
        nameof(OpticalPortText) => OpticalPortError,
        nameof(ElectricalRoute) => ElectricalRouteError,
        _ => ""
    };
    /// <summary>
    /// 选择器。
    /// </summary>
    public HardwarePickerViewModel Picker { get; }
    /// <summary>
    /// 是否正在替换现有选择。
    /// </summary>
    public bool IsReplacing
    {
        get;
        set
        {
            if (value && !field)
            {
                IsEditingDetails = false;
                if (_replacementCandidates is not null) _replacementCandidates.SearchText = "";
            }
            SetProperty(ref field, value);
        }
    }

    public bool IsEditingDetails
    {
        get;
        set
        {
            if (value) IsReplacing = false;
            SetProperty(ref field, value);
        }
    }
    /// <summary>
    /// 移除选中项命令。
    /// </summary>
    public IRelayCommand RemoveCommand { get; }
    /// <summary>
    /// 替换当前选择命令。
    /// </summary>
    public IRelayCommand ReplaceCommand { get; }
    /// <summary>展开替换区时才创建独立的筛选视图。</summary>
    public StationDeviceCandidatesViewModel ReplacementCandidates =>
        _replacementCandidates ??= new(_group.AvailableDevices, _replaceDeviceCommand);
    /// <summary>
    /// 将界面中的设备选择转换为工位绑定配置。
    /// </summary>
    /// <returns>工位设备绑定配置。</returns>
    public StationDeviceBinding ToBinding() => new(Id, Key.Trim(), Alias.Trim(), _group.DeviceKind, _deviceId)
    {
        OpticalPort = IsOpticalSwitch ? OpticalPort : null,
        ElectricalRoute = IsElectricalSwitch && !string.IsNullOrWhiteSpace(ElectricalRoute) ? ElectricalRoute.Trim() : null
    };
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
    public void Dispose()
    {
        _replacementCandidates?.Dispose();
        Picker.PropertyChanged -= PickerChanged;
        Picker.Dispose();
    }
}
