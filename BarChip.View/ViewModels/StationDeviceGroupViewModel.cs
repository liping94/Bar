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

public sealed class StationDeviceChoiceViewModel : BindableBase
{
    private readonly StationDeviceGroupViewModel _group;
    public HardwareReferenceViewModel Device { get; }
    public StationDeviceChoiceViewModel(StationDeviceGroupViewModel group, HardwareReferenceViewModel device) { _group = group; Device = device; }
    public bool IsSelected
    {
        get => _group.Bindings.Any(b => b.DeviceId == Device.Id);
        set { if (value != IsSelected) _group.Toggle(this, value); RaisePropertyChanged(); }
    }
    internal void Refresh() => RaisePropertyChanged(nameof(IsSelected));
}

public sealed class StationDeviceBindingViewModel : BindableBase, IDisposable
{
    private readonly StationDeviceGroupViewModel _group;
    private Guid _deviceId;
    private bool _updating;
    public StationDeviceBindingViewModel(StationDeviceGroupViewModel group, StationDeviceBinding binding, HardwareService hardware)
    {
        _group = group; Id = binding.Id; Key = OriginalKey = binding.Key ?? ""; Alias = binding.Alias ?? ""; _deviceId = binding.DeviceId;
        Picker = new(hardware, group.Kind); Picker.Select(binding.DeviceId);
        Picker.PropertyChanged += PickerChanged;
        RemoveCommand = new RelayCommand(() => group.Remove(this));
        ReplaceCommand = new RelayCommand(() => IsReplacing = !IsReplacing);
    }
    public Guid Id { get; }
    public Guid DeviceId => _deviceId;
    public string OriginalKey { get; }
    public string Key { get; set => SetProperty(ref field, value); }
    public string Alias { get; set => SetProperty(ref field, value); }
    public HardwarePickerViewModel Picker { get; }
    public bool IsReplacing { get; set => SetProperty(ref field, value); }
    public IRelayCommand RemoveCommand { get; }
    public IRelayCommand ReplaceCommand { get; }
    public StationDeviceBinding ToBinding() => new(Id, Key.Trim(), Alias.Trim(), _group.DeviceKind, _deviceId);
    private void PickerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Picker.Selected) || _updating || Picker.Selected.Id == _deviceId) return;
        if (Picker.Selected.Id is not { } id || _group.Owner.AllBindings.Any(b => b != this && b.DeviceId == id))
        {
            _group.Owner.ReportError("请选择未在本工位重复配置的同类型设备。移除请使用移除按钮。");
            _updating = true; try { Picker.Select(_deviceId); } finally { _updating = false; }
            return;
        }
        _deviceId = id; RaisePropertyChanged(nameof(DeviceId)); _group.RefreshSelections();
        _group.Owner.ReportError("");
    }
    public void Dispose() { Picker.PropertyChanged -= PickerChanged; Picker.Dispose(); }
}

public sealed class StationDeviceGroupViewModel : BindableBase, IDisposable
{
    private readonly HardwareService _hardware;
    internal StationInfoViewModel Owner { get; }
    public HardwareKind Kind { get; }
    public StationDeviceKinds DeviceKind { get; }
    public string Title => Kind.Title();
    public string Summary => Bindings.Count == 0 ? "未选择 · 点击批量添加" : $"已选 {Bindings.Count} 台 · 点击批量添加";
    public ObservableCollection<StationDeviceChoiceViewModel> Choices { get; } = new();
    public ObservableCollection<StationDeviceBindingViewModel> Bindings { get; } = new();
    public StationDeviceGroupViewModel(StationInfoViewModel owner, HardwareService hardware, HardwareKind kind, IEnumerable<StationDeviceBinding> bindings)
    {
        Owner = owner; _hardware = hardware; Kind = kind;
        DeviceKind = kind switch { HardwareKind.SourceMeter => StationDeviceKinds.SourceMeter, HardwareKind.Spectrometer => StationDeviceKinds.Spectrometer, _ => StationDeviceKinds.MotionController };
        foreach (var binding in bindings.Where(b => b.Kind == DeviceKind)) Bindings.Add(new(this, binding, hardware));
        CollectionChangedEventManager.AddHandler(hardware.Devices, CatalogChanged);
        RefreshChoices();
    }
    private void CatalogChanged(object? sender, NotifyCollectionChangedEventArgs args) => RefreshChoices();
    private void RefreshChoices()
    {
        var old = Choices.ToDictionary(c => c.Device.Id!.Value);
        Choices.Clear();
        foreach (var info in _hardware.Devices.Where(d => d.Kind == Kind))
        {
            if (!old.TryGetValue(info.Id, out var choice)) choice = new(this, new(info.Id, Kind));
            choice.Device.Update(info, _hardware.GetRuntime(info.Id)); Choices.Add(choice);
        }
    }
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
    internal void Remove(StationDeviceBindingViewModel row)
    {
        var references = Owner.References(row.OriginalKey).Concat(Owner.References(row.Key)).Distinct().ToArray();
        if (references.Length > 0) { Owner.ReportError($"Key“{row.OriginalKey}”正被 {string.Join("、", references)} 使用，不能移除；更换硬件请使用“替换”。"); return; }
        Bindings.Remove(row); row.Dispose(); Owner.ReportError(""); RefreshSelections();
    }
    internal void RefreshSelections() { foreach (var choice in Choices) choice.Refresh(); RaisePropertyChanged(nameof(Summary)); }
    public void Dispose() { CollectionChangedEventManager.RemoveHandler(_hardware.Devices, CatalogChanged); foreach (var row in Bindings) row.Dispose(); }
}
