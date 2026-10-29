using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BarChip.PermissionControl;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Tools.Extension;
using Instrument.Metadata;
using Instrument.Models;
using Instrument.Units;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class SourceRangeRowViewModel : BindableBase
{
    private readonly SourceMeterRangesViewModel _owner;
    /// <summary>
    /// 当前条目。
    /// </summary>
    internal ConfiguredSourceRange Entry { get; private set; }
    /// <summary>
    /// 初始化 SourceRangeRowViewModel 实例。
    /// </summary>
    /// <param name="entry">当前条目。</param>
    /// <param name="owner">所属对象。</param>
    public SourceRangeRowViewModel(ConfiguredSourceRange entry, SourceMeterRangesViewModel owner) => (Entry, _owner) = (entry, owner);
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id => Entry.Id;
    /// <summary>
    /// 档位或数值范围文本。
    /// </summary>
    public string RangeText => UnitCatalog.Format(Entry.Value, Entry.UnitCode);
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool Enabled { get => Entry.Enabled; set { if (value != Enabled) Update(Entry with { Enabled = value, IsDefault = value && Entry.IsDefault }); } }
    /// <summary>
    /// 是否为默认项。
    /// </summary>
    public bool IsDefault { get => Entry.IsDefault; set { if (value && Enabled && !IsDefault) _owner.MakeDefault(this); } }
    /// <summary>
    /// 用户自定义别名。
    /// </summary>
    public string Alias { get => Entry.Alias; set { if (value != Alias) Update(Entry with { Alias = value }); } }
    /// <summary>
    /// 更新当前对象的显示或运行状态。
    /// </summary>
    /// <param name="entry">当前条目。</param>
    internal void Update(ConfiguredSourceRange entry) { if (!_owner.CanEdit) return; Entry = entry; _owner.Commit(); RaisePropertyChanged(""); }
}

public sealed partial class SourceMeterRangesViewModel : BindableBase, IDisposable
{
    private readonly HardwareItemViewModel _owner;
    private readonly HardwareService? _hardware;
    private bool _loading;
    /// <summary>
    /// 初始化 SourceMeterRangesViewModel 实例。
    /// </summary>
    /// <param name="owner">所属对象。</param>
    /// <param name="hardware">硬件访问服务。</param>
    public SourceMeterRangesViewModel(HardwareItemViewModel owner, HardwareService? hardware)
    {
        _owner = owner; _hardware = hardware;
        owner.PropertyChanged += OwnerChanged;
        Reload();
    }
    /// <summary>
    /// 是否允许编辑。
    /// </summary>
    public bool CanEdit => _owner.CanEdit && PermissionSession.Current.CanAccess("System.Settings.Hardware");
    /// <summary>
    /// 角色集合。
    /// </summary>
    public IReadOnlyList<SourceRangeRoleDefinition> Roles => SourceRangeRoles.All;
    /// <summary>
    /// 当前选中的角色信息。
    /// </summary>
    public SourceRangeRoleDefinition SelectedRole
    {
        get; set { if (SetProperty(ref field, value) && value is not null) { SelectedUnit = Units.First(); ReloadRows(); RaisePropertyChanged(nameof(Units)); } }
    } = SourceRangeRoles.Get(SourceRangeRole.Current);
    /// <summary>
    /// 可选单位。
    /// </summary>
    public IReadOnlyList<UnitDefinition> Units => UnitCatalog.For(SelectedRole.Quantity);
    /// <summary>
    /// 当前选中的数值单位。
    /// </summary>
    public UnitDefinition SelectedUnit { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(UnitPreview)); } } = UnitCatalog.Get(UnitId.Ampere);
    /// <summary>
    /// 档位数值输入。
    /// </summary>
    public string InputValue { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(UnitPreview)); } } = "";
    /// <summary>
    /// 档位别名输入。
    /// </summary>
    public string InputAlias { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 提示或日志消息。
    /// </summary>
    public string Message { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 单位换算预览。
    /// </summary>
    public string UnitPreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(InputValue) || SelectedUnit.ScaleToBase == 1m) return "";
            try { var value = ParseInput(); return $"{UnitCatalog.Format(value, SelectedUnit.Code)} = {UnitCatalog.Format(new PhysicalValue(value, SelectedUnit.Id).BaseValue, UnitCatalog.BaseUnit(SelectedUnit.Quantity).Code)}"; }
            catch (Exception e) when (e is FormatException or OverflowException) { return ""; }
        }
    }
    /// <summary>
    /// 行集合。
    /// </summary>
    public ObservableCollection<SourceRangeRowViewModel> Rows { get; } = new();
    /// <summary>
    /// 当前可选的设备档位定义。
    /// </summary>
    public IReadOnlyList<SourceRangeDefinition> AvailableDefinitions => Model?.Ranges.Where(r => r.Role == SelectedRole.Role).ToArray() ?? Array.Empty<SourceRangeDefinition>();
    /// <summary>
    /// 是否具有配置定义集合。
    /// </summary>
    public bool HasDefinitions => AvailableDefinitions.Count > 0;
    /// <summary>
    /// 当前选中的配置定义。
    /// </summary>
    public SourceRangeDefinition? SelectedDefinition { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 复制配置的来源。
    /// </summary>
    public HardwareInfo? CopySource { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 可用的复制来源。
    /// </summary>
    public IReadOnlyList<HardwareInfo> CopySources => _hardware?.Devices.Where(d => d.Id != _owner.Id && Resolve(d)?.Id == Model?.Id && d.SourceRanges is not null).ToArray() ?? Array.Empty<HardwareInfo>();
    /// <summary>
    /// 是否存在可复制的型号来源。
    /// </summary>
    public bool HasCopySources => CopySources.Count > 0;
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    private InstrumentModelDescriptor? Model => Resolve(_owner.Draft);
    /// <summary>
    /// 设备型号标识。
    /// </summary>
    internal string? ModelId => Model?.Id;
    /// <summary>
    /// 解析指定键对应的对象或路径。
    /// </summary>
    /// <param name="info">描述信息。</param>
    /// <returns>匹配的设备型号描述；未找到时为 null。</returns>
    internal static InstrumentModelDescriptor? Resolve(HardwareInfo info) => InstrumentModelCatalog.BuiltIn.Find(info.ModelId);
    /// <summary>
    /// 条目集合。
    /// </summary>
    private List<ConfiguredSourceRange> Entries => _owner.Draft.SourceRanges?.Entries ?? new();
    /// <summary>
    /// 在所属设备配置变化后刷新档位列表。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_loading) return;
        if (e.PropertyName == nameof(HardwareItemViewModel.Draft)) Reload();
        if (e.PropertyName == nameof(HardwareItemViewModel.CanEdit))
        { RaisePropertyChanged(nameof(CanEdit)); AddRangeCommand.NotifyCanExecuteChanged(); CopyRangesCommand.NotifyCanExecuteChanged(); }
    }
    /// <summary>
    /// 重新加载数据并刷新编辑状态。
    /// </summary>
    internal void Reload()
    {
        ReloadRows(); RaisePropertyChanged(nameof(CopySources)); RaisePropertyChanged(nameof(HasCopySources));
        AddRangeCommand.NotifyCanExecuteChanged(); CopyRangesCommand.NotifyCanExecuteChanged();
    }
    /// <summary>
    /// 重新加载行集合。
    /// </summary>
    private void ReloadRows()
    {
        _loading = true;
        try { Rows.Clear(); foreach (var entry in Entries.Where(e => e.Role == SelectedRole.Role)) Rows.Add(new(entry, this)); }
        finally { _loading = false; }
        SelectedDefinition = null;
        RaisePropertyChanged(nameof(AvailableDefinitions)); RaisePropertyChanged(nameof(HasDefinitions));
    }
    /// <summary>
    /// 提交当前档位编辑并更新关联配置。
    /// </summary>
    internal void Commit()
    {
        if (_loading || !CanEdit || Model is null) return;
        var entries = Entries.Where(e => e.Role != SelectedRole.Role).Concat(Rows.Select(r => r.Entry)).ToList();
        _loading = true;
        try { _owner.Draft.SourceRanges = new() { ModelId = Model.Id, CapabilityVersion = Model.CapabilityVersion, Revision = _owner.Draft.SourceRanges?.Revision ?? 0, Entries = entries }; }
        finally { _loading = false; }
    }
    /// <summary>
    /// 将选中档位设置为当前角色的默认档位。
    /// </summary>
    /// <param name="row">当前行。</param>
    internal void MakeDefault(SourceRangeRowViewModel row)
    {
        if (!CanEdit) return;
        _loading = true;
        try { foreach (var item in Rows) item.Update(item.Entry with { IsDefault = item == row }); }
        finally { _loading = false; }
        Commit();
    }
    /// <summary>
    /// 解析档位输入并验证数值及单位。
    /// </summary>
    /// <returns>解析或换算后的十进制数值。</returns>
    private decimal ParseInput()
    {
        return UnitCatalog.ParseNumber(InputValue, CultureInfo.CurrentCulture);
    }
    /// <summary>
    /// 添加一个配置条目。
    /// </summary>
    /// <param name="entry">当前条目。</param>
    private void Add(ConfiguredSourceRange entry)
    {
        if (!CanEdit || Model is null) { Message = BarChip.Language.LangService.Instance.GetValue("UiDeviceCannotBeEditedOrNoModelIsSelected"); return; }
        var role = SelectedRole;
        var value = UnitCatalog.ParseValue(entry.Value, entry.UnitCode, role.Quantity).BaseValue;
        if (entry.Value <= 0m) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiRangeMaximumMustBeGreaterThan0"));
        if (Rows.Any(r => UnitCatalog.ParseValue(r.Entry.Value, r.Entry.UnitCode, role.Quantity).BaseValue == value)) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiThisRangeAlreadyExists"));
        if (!string.IsNullOrEmpty(entry.ProtocolKey) && !System.Text.RegularExpressions.Regex.IsMatch(entry.ProtocolKey, @"^[A-Za-z0-9_.:\-]{1,64}$")) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiProtocolRangeKeysMustContain164LettersNumbers"));
        if (!string.IsNullOrEmpty(entry.ProtocolKey) && Rows.Any(r => r.Entry.ProtocolKey == entry.ProtocolKey)) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiDuplicateProtocolRangeKey"));
        Rows.Add(new(entry, this)); Commit(); Message = "";
    }
    /// <summary>
    /// 根据手动输入添加源表档位。
    /// </summary>
    [RelayCommand] private void AddManual()
    {
        try { Add(new() { Id = $"pending/{Guid.NewGuid():N}", Role = SelectedRole.Role, Value = ParseInput(), UnitCode = SelectedUnit.Code, Alias = InputAlias.Trim() }); }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or InvalidOperationException) { Message = e.Message; }
    }
    /// <summary>
    /// 从设备能力目录添加源表档位。
    /// </summary>
    [RelayCommand] private void AddDefinition()
    {
        if (SelectedDefinition is null) { Message = BarChip.Language.LangService.Instance.GetValue("UiSelectAnAvailableModelRange"); return; }
        try { Add(ConfiguredSourceRange.From(SelectedDefinition) with { Alias = InputAlias.Trim() }); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or OverflowException) { Message = e.Message; }
    }
    /// <summary>
    /// 移除指定配置条目。
    /// </summary>
    /// <param name="row">当前行。</param>
    [RelayCommand] private void Remove(SourceRangeRowViewModel? row)
    {
        if (!CanEdit || row is null) return;
        Rows.Remove(row); Commit(); Message = "";
    }
    /// <summary>
    /// 复制当前选中项的数据。
    /// </summary>
    [RelayCommand] private void Copy()
    {
        if (!CanEdit || CopySource?.SourceRanges is not { } source || Resolve(CopySource)?.Id != Model?.Id) { Message = BarChip.Language.LangService.Instance.GetValue("UiSelectASavedDeviceOfTheSameModel"); return; }
        var count = 0;
        foreach (var entry in source.Entries.Where(e => e.Role == SelectedRole.Role))
        {
            var baseValue = UnitCatalog.ParseValue(entry.Value, entry.UnitCode, SelectedRole.Quantity).BaseValue;
            if (Rows.Any(r => r.Id == entry.Id || !string.IsNullOrEmpty(entry.ProtocolKey) && r.Entry.ProtocolKey == entry.ProtocolKey || UnitCatalog.ParseValue(r.Entry.Value,r.Entry.UnitCode,SelectedRole.Quantity).BaseValue == baseValue)) continue;
            Rows.Add(new(entry with { IsDefault = false }, this)); count++;
        }
        Commit(); Message = count == 0 ? BarChip.Language.LangService.Instance.GetValue("UiNoRangesAvailableToAdd") : "";
    }
    /// <summary>
    /// 清空档位编辑输入并恢复缺省值。
    /// </summary>
    internal void ResetInput()
    {
        InputValue = ""; InputAlias = ""; Message = "";
        SelectedUnit = Units.First(); SelectedDefinition = null; CopySource = null;
    }
    /// <summary>
    /// 是否允许打开对话框。
    /// </summary>
    private bool CanOpenDialog => CanEdit && Model is not null;
    /// <summary>
    /// 打开档位编辑窗口并添加新档位。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOpenDialog))]
    private async Task AddRangeAsync()
    {
        if (!CanOpenDialog) return;
        await Dialog.Show<SourceRangeDialogView>(token: "HomePage")
            .Initialize<SourceRangeDialogViewModel>(vm => vm.Initialize(this, false)).GetResultAsync<bool>();
    }
    /// <summary>
    /// 打开复制窗口并复制现有档位。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOpenDialog))]
    private async Task CopyRangesAsync()
    {
        if (!CanOpenDialog) return;
        await Dialog.Show<SourceRangeDialogView>(token: "HomePage")
            .Initialize<SourceRangeDialogViewModel>(vm => vm.Initialize(this, true)).GetResultAsync<bool>();
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() => _owner.PropertyChanged -= OwnerChanged;
}
