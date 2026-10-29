using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using BarChip.Hardware.Abstractions;
using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class StationDeviceChoiceViewModel : BarChip.Share.Localization.LocalizedBindableBase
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

public sealed class StationDeviceBindingViewModel : BarChip.Share.Localization.LocalizedBindableBase, IDisposable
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
            _group.Owner.ReportError(BarChip.Language.LangService.Instance.GetValue("UiSelectADeviceOfTheSameTypeThatIs"));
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

public sealed class StationDeviceGroupViewModel : BarChip.Share.Localization.LocalizedBindableBase, IDisposable
{
    private readonly HardwareService _hardware;
    /// <summary>
    /// 所属对象。
    /// </summary>
    internal StationInfoViewModel Owner { get; }
    /// <summary>
    /// 种类。
    /// </summary>
    public HardwareKind Kind { get; }
    /// <summary>
    /// 设备种类。
    /// </summary>
    public StationDeviceKinds DeviceKind { get; }
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title => Kind.Title();
    /// <summary>
    /// 摘要信息。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Summary => Bindings.Count == 0 ? BarChip.Language.LangService.Instance.GetValue("UiNothingSelectedClickToAddDevices") : BarChip.Language.LangService.Instance.Format("Ui0SelectedClickToAddAll", Bindings.Count);
    /// <summary>
    /// 可选项。
    /// </summary>
    public ObservableCollection<StationDeviceChoiceViewModel> Choices { get; } = new();
    /// <summary>当前工位尚未使用的同类设备，点击即可添加。</summary>
    public ObservableCollection<HardwareReferenceViewModel> AvailableDevices { get; } = new();
    public IRelayCommand<HardwareReferenceViewModel> AddDeviceCommand { get; }
    /// <summary>
    /// 绑定集合。
    /// </summary>
    public ObservableCollection<StationDeviceBindingViewModel> Bindings { get; } = new();
    /// <summary>
    /// 初始化 StationDeviceGroupViewModel 实例。
    /// </summary>
    /// <param name="owner">所属对象。</param>
    /// <param name="hardware">硬件访问服务。</param>
    /// <param name="kind">种类。</param>
    /// <param name="bindings">绑定集合。</param>
    public StationDeviceGroupViewModel(StationInfoViewModel owner, HardwareService hardware, HardwareKind kind, IEnumerable<StationDeviceBinding> bindings)
    {
        Owner = owner; _hardware = hardware; Kind = kind;
        AddDeviceCommand = new RelayCommand<HardwareReferenceViewModel>(device =>
        {
            var choice = Choices.FirstOrDefault(candidate => candidate.Device.Id == device?.Id);
            if (choice is not null) Toggle(choice, true);
        });
        DeviceKind = kind switch { HardwareKind.SourceMeter => StationDeviceKinds.SourceMeter, HardwareKind.Spectrometer => StationDeviceKinds.Spectrometer, _ => StationDeviceKinds.MotionController };
        foreach (var binding in bindings.Where(b => b.Kind == DeviceKind)) Bindings.Add(new(this, binding, hardware));
        CollectionChangedEventManager.AddHandler(hardware.Devices, CatalogChanged);
        RefreshChoices();
    }
    /// <summary>
    /// 在设备目录变化后同步相关配置。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="args">事件参数。</param>
    private void CatalogChanged(object? sender, NotifyCollectionChangedEventArgs args) => RefreshChoices();
    /// <summary>
    /// 刷新可选项。
    /// </summary>
    private void RefreshChoices()
    {
        var old = Choices.ToDictionary(c => c.Device.Id!.Value);
        Choices.Clear();
        foreach (var info in _hardware.Devices.Where(d => d.Kind == Kind))
        {
            if (!old.TryGetValue(info.Id, out var choice)) choice = new(this, new(info.Id, Kind));
            choice.Device.Update(info, _hardware.GetRuntime(info.Id)); Choices.Add(choice);
        }
        RefreshAvailableDevices();
    }

    private void RefreshAvailableDevices()
    {
        var available = Choices.Where(choice => !choice.IsSelected).Select(choice => choice.Device).ToArray();
        foreach (var device in AvailableDevices.Except(available).ToArray()) AvailableDevices.Remove(device);
        foreach (var device in available) if (!AvailableDevices.Contains(device)) AvailableDevices.Add(device);
        foreach (var row in Bindings) row.RefreshAvailableDevices(available);
    }
    /// <summary>
    /// 切换当前选项的状态。
    /// </summary>
    /// <param name="choice">待处理的选择项。</param>
    /// <param name="selected">当前选中项。</param>
    internal void Toggle(StationDeviceChoiceViewModel choice, bool selected)
    {
        if (!selected) { var row = Bindings.FirstOrDefault(b => b.DeviceId == choice.Device.Id); if (row is not null) Remove(row); return; }
        if (choice.Device.Id is not { } id || Owner.AllBindings.Any(b => b.DeviceId == id)) return;
        var prefix = Kind switch { HardwareKind.SourceMeter => "smu", HardwareKind.Spectrometer => "osa", _ => "motion" };
        var index = 1; while (Owner.AllBindings.Any(b => b.Key.Trim() == prefix + index)) index++;
        var alias = choice.Device.Name; var suffix = 2;
        while (Owner.AllBindings.Any(b => b.Alias.Trim().Equals(alias, StringComparison.OrdinalIgnoreCase))) alias = choice.Device.Name + " " + suffix++;
        Bindings.Add(new(this, new(Guid.NewGuid(), prefix + index, alias, DeviceKind, id), _hardware));
        Owner.ReportError(""); RefreshSelections();
    }
    /// <summary>
    /// 移除指定配置条目。
    /// </summary>
    /// <param name="row">当前行。</param>
    internal void Remove(StationDeviceBindingViewModel row)
    {
        var references = Owner.References(row.OriginalKey).Concat(Owner.References(row.Key)).Distinct().ToArray();
        if (references.Length > 0) { Owner.ReportError(BarChip.Language.LangService.Instance.Format("UiKey0IsUsedBy1AndCannotBe", row.OriginalKey, string.Join("、", references))); return; }
        Bindings.Remove(row); row.Dispose(); Owner.ReportError(""); RefreshSelections();
    }
    /// <summary>
    /// 刷新选择状态。
    /// </summary>
    internal void RefreshSelections()
    {
        foreach (var choice in Choices) choice.Refresh();
        RefreshAvailableDevices();
        RaisePropertyChanged(nameof(Summary));
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() { CollectionChangedEventManager.RemoveHandler(_hardware.Devices, CatalogChanged); foreach (var row in Bindings) row.Dispose(); }
}
