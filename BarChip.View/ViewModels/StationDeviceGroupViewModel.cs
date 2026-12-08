using BarChip.View.Services.Devices;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using BarChip.Hardware.Abstractions;
using BarChip.View.Models;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public sealed class StationDeviceGroupViewModel : Share.Localization.LocalizedBindableBase, IDisposable
{
    private readonly HardwareService _hardware;
    /// <summary>
    /// 所属对象。
    /// </summary>
    public StationInfoViewModel Owner { get; }
    /// <summary>
    /// 种类。
    /// </summary>
    public HardwareKind Kind { get; }
    /// <summary>
    /// 设备种类。
    /// </summary>
    public StationDeviceKinds DeviceKind { get; }
    public bool IsSourceMeter => Kind == HardwareKind.SourceMeter;
    /// <summary>
    /// 标题。
    /// </summary>
    [Language.LocalizedProperty] public string Title => Kind.Title();
    /// <summary>
    /// 摘要信息。
    /// </summary>
    [Language.LocalizedProperty] public string Summary => Bindings.Count == 0 ? Language.LangService.Instance.GetValue("UiNothingSelectedClickToAddDevices") : Language.LangService.Instance.Format("Ui0SelectedClickToAddAll", Bindings.Count);
    /// <summary>
    /// 可选项。
    /// </summary>
    public ObservableCollection<StationDeviceChoiceViewModel> Choices { get; } = new();
    /// <summary>当前工位尚未使用的同类设备，点击即可添加。</summary>
    public ObservableCollection<HardwareReferenceViewModel> AvailableDevices { get; } = new();
    public StationDeviceCandidatesViewModel AddCandidates { get; }

    public bool IsAddingDevice
    {
        get;
        set
        {
            if (value && !field) AddCandidates.SearchText = "";
            SetProperty(ref field, value);
        }
    }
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
        AddCandidates = new(AvailableDevices, new RelayCommand<HardwareReferenceViewModel>(device =>
        {
            var choice = Choices.FirstOrDefault(candidate => candidate.Device.Id == device?.Id);
            if (choice is null || choice.IsSelected) return;
            Toggle(choice, true);
            IsAddingDevice = false;
        }));
        DeviceKind = kind.ToStationKind();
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
        foreach (var info in _hardware.StationDevices.Where(d => d.Kind == Kind))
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
        foreach (var device in available.Except(AvailableDevices).ToArray()) AvailableDevices.Add(device);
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
        var prefix = Kind switch
        {
            HardwareKind.SourceMeter => "smu",
            HardwareKind.Spectrometer => "osa",
            HardwareKind.MotionController => "motion",
            HardwareKind.OpticalSwitch => "opticalSwitch",
            HardwareKind.ElectricalSwitch => "electricalSwitch",
            HardwareKind.DigitalMultimeter => "dmm",
            _ => throw new InvalidOperationException("未知设备类别。")
        };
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
        if (references.Length > 0) { Owner.ReportError(Language.LangService.Instance.Format("UiKey0IsUsedBy1AndCannotBe", row.OriginalKey, string.Join("、", references))); return; }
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
    public void Dispose()
    {
        CollectionChangedEventManager.RemoveHandler(_hardware.Devices, CatalogChanged);
        AddCandidates.Dispose();
        foreach (var row in Bindings) row.Dispose();
    }
}
