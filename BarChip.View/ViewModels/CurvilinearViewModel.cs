using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BarChip.Flow;
using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>公共类型编辑器，不接收工位参数，不持有 ScottPlot 控件。</summary>
public partial class CurvilinearViewModel : BindableBase, INavigationAware
{
    private bool _initialized;
    private string _typeDialogMode = "new", _colorTarget = "axis";
    private int _viewportSequence;
    private long _bindingsRevision;
    public CurvilinearViewModel(AppContext context)
    {
        Store = context.PlotTypes;
        TypeView = CollectionViewSource.GetDefaultView(Types);
        TypeView.Filter = o => o is PlotTypeEditor t && (!OnlyDirty || t.IsDirty) && (string.IsNullOrWhiteSpace(Search) || $"{t.ConfigId} {t.Name}".Contains(Search, StringComparison.OrdinalIgnoreCase));
    }
    public PlotTypeConfigurationService Store { get; }
    public ObservableCollection<PlotTypeEditor> Types { get; } = new();
    public ICollectionView TypeView { get; }
    public string Search { get; set { if (SetProperty(ref field, value)) TypeView.Refresh(); } } = "";
    public bool OnlyDirty { get; set { if (SetProperty(ref field, value)) TypeView.Refresh(); } }
    public bool IsBusy { get; private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(CanEdit)); RefreshCommands(); } } }
    public bool CanEdit => _initialized && !IsBusy;
    public string Message { get; private set => SetProperty(ref field, value); } = "正在加载公共曲线类型…";
    public string ErrorMessage { get; private set { if(SetProperty(ref field, value)) RaisePropertyChanged(nameof(Notice)); } } = "";
    public string Notice => ErrorMessage.Length > 0 ? ErrorMessage : SelectedType?.Error ?? "";
    public PlotTypeEditor? SelectedType { get; set { if (SetProperty(ref field, value)) { SelectedAxis = value?.Axes.FirstOrDefault(); SelectedSeries = value?.Series.FirstOrDefault(); InspectorTab = 0; IsInspectorOpen = false; IsMoreOpen = false; UpdatePreview(); RefreshCommands(); RaisePropertyChanged(nameof(UsageSummary)); } } }
    public PlotAxisEditor? SelectedAxis { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(AxisBindings)); RefreshCommands(); } } }
    public PlotSeriesEditor? SelectedSeries { get; set { if (SetProperty(ref field, value)) { if (value is not null) InspectorTab = 1; RefreshCommands(); } } }
    public int InspectorTab { get; set => SetProperty(ref field, value); }
    public bool IsInspectorOpen { get; set => SetProperty(ref field, value); }
    public bool IsMoreOpen { get; set => SetProperty(ref field, value); }
    public bool IsUsageOpen { get; set => SetProperty(ref field, value); }
    public string UsageError { get; private set => SetProperty(ref field, value); } = "";
    public ObservableCollection<PlotUsageEditor> UsageBindings { get; } = new();
    public IReadOnlyList<PlotChoice<string>> SavedTypeChoices { get; private set => SetProperty(ref field, value); } = [];
    public string UsageSummary
    {
        get
        {
            var usages = PlotUsage.All.Where(u => SelectedType is not null && Store.ResolveUsage(u.Key) == SelectedType.ConfigId && Store.Find(SelectedType.ConfigId) is not null).Select(u => u.Name).ToArray();
            return usages.Length == 0 ? "尚未应用 · 在“图表应用”中选择" : "应用于 " + string.Join("、", usages);
        }
    }
    public string AxisBindings => SelectedType is null || SelectedAxis is null ? "" : string.Join("、", SelectedType.Series.Where(s => s.XAxisId == SelectedAxis.Id || s.YAxisId == SelectedAxis.Id).Select(s => s.Name));
    public PlotTypeDefinition? PreviewConfiguration { get; private set => SetProperty(ref field, value); }
    public IReadOnlyList<OperationCurveSeries> PreviewSeries { get; private set => SetProperty(ref field, value); } = Array.Empty<OperationCurveSeries>();
    public PlotViewportRequest? ViewportRequest { get; private set => SetProperty(ref field, value); }
    public bool IsTypeDialogOpen { get; private set => SetProperty(ref field, value); }
    public string TypeDialogTitle { get; private set => SetProperty(ref field, value); } = "";
    public string TypeName { get; set => SetProperty(ref field, value); } = "";
    public string TypeId { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(TypeBindingHint)); } } = "";
    public bool IsTypeIdReadOnly => _typeDialogMode == "rename";
    public bool IsNewType => _typeDialogMode == "new";
    public string SelectedTemplate
    {
        get;
        set
        {
            if (!SetProperty(ref field, value) || !IsNewType) return;
            TypeId = value == "EMPTY" ? "" : UniqueId(value);
            TypeName = value switch { "LIV" => "LIV 特性曲线", "IRVR" => "IRVR 特性曲线", "SPECTRUM" => "光谱曲线", "EA" => "EA 曲线表", "SOA" => "SOA 曲线表", _ => "" };
        }
    } = "EMPTY";
    public string TypeBindingHint => "创建并保存后，在“图表应用”中选择哪种实际图表使用它。ID 用于识别配置，Series 数据键用于匹配测量数据。";
    public static IReadOnlyList<PlotChoice<string>> Templates { get; } = [new("EMPTY", "空白配置"), new("LIV", "LIV · 电流 / 光功率 / 电压"), new("IRVR", "IRVR · 反向电压 / 反向电流"), new("SPECTRUM", "光谱 · 波长 / 光谱强度"), new("EA", "EA · 通用模板"), new("SOA", "SOA · 通用模板"),new("IRVR", "IRVR · 反向电压 / 反向电流")];
    public string DialogError { get; private set => SetProperty(ref field, value); } = "";
    public bool IsDeleteAxisOpen { get; private set => SetProperty(ref field, value); }
    public bool IsDiscardOpen { get; private set => SetProperty(ref field, value); }
    public bool IsHelpOpen { get; set => SetProperty(ref field, value); }
    public IEnumerable<PlotAxisEditor> ReplacementAxes => SelectedType?.Axes.Where(a => a.Direction == SelectedAxis?.Direction && a.Id != SelectedAxis.Id) ?? Enumerable.Empty<PlotAxisEditor>();
    public PlotAxisEditor? ReplacementAxis { get; set => SetProperty(ref field, value); }
    public bool IsColorOpen { get; set => SetProperty(ref field, value); }
    public string ColorDraft { get; set => SetProperty(ref field, value); } = "#A6AEF5";
    public static IReadOnlyList<PlotChoice<PlotLegendPosition>> LegendPositions { get; } = [new(PlotLegendPosition.TopLeft, "左上"), new(PlotLegendPosition.TopRight, "右上"), new(PlotLegendPosition.BottomLeft, "左下"), new(PlotLegendPosition.BottomRight, "右下")];
    public static IReadOnlyList<PlotChoice<PlotLineStyle>> LineStyles { get; } = [new(PlotLineStyle.Solid, "实线"), new(PlotLineStyle.Dash, "虚线"), new(PlotLineStyle.Dot, "点线"), new(PlotLineStyle.DashDot, "点划线")];
    public static IReadOnlyList<PlotChoice<PlotMarker>> Markers { get; } = [new(PlotMarker.None, "无"), new(PlotMarker.Circle, "圆形"), new(PlotMarker.Square, "方形"), new(PlotMarker.Diamond, "菱形")];
    public static IReadOnlyList<PlotChoice<string>> Formats { get; } = [new("G5", "自动"), new("F0", "整数"), new("F1", "1 位小数"), new("F2", "2 位小数"), new("F3", "3 位小数"), new("E2", "科学计数")];
    public static IReadOnlyList<PlotChoice<int>> Divisions { get; } = [new(0, "不显示"), new(2, "2 等分"), new(5, "5 等分"), new(10, "10 等分")];

    [RelayCommand]
    private async Task LoadedAsync()
    {
        if (_initialized || IsBusy) return; IsBusy = true; ErrorMessage = "";
        try { await Store.InitializeAsync(); foreach (var t in Store.GetAll()) AddEditor(new(t)); _initialized = true; SelectedType = Types.FirstOrDefault(); InspectorTab = 0; Message = Types.Count == 0 ? "尚未创建曲线配置。点击“新增曲线类型”开始。" : "一份类型配置，多张图共用 · 预览使用示例数据"; }
        catch (Exception ex) { ErrorMessage = ex.GetBaseException().Message; Message = "配置未加载，请重试。"; }
        finally { IsBusy = false; RaisePropertyChanged(nameof(CanEdit)); }
    }
    private void AddEditor(PlotTypeEditor type) { Types.Add(type); type.EditedEvent += OnEdited; }
    private void OnEdited(object? sender, EventArgs e) { ErrorMessage = ""; TypeView.Refresh(); if (ReferenceEquals(sender, SelectedType)) UpdatePreview(); RefreshCommands(); }
    private void UpdatePreview()
    {
        RaisePropertyChanged(nameof(Notice));
        RaisePropertyChanged(nameof(AxisBindings));
        if (SelectedType is null)
        {
            PreviewConfiguration = null; PreviewSeries = Array.Empty<OperationCurveSeries>();
            Message = Types.Count == 0 ? "尚未创建曲线配置。点击“新增曲线类型”开始。" : "请选择左侧曲线类型，或调整筛选条件。";
            return;
        }
        if (SelectedType.Error.Length > 0) { Message = "参数待修正：" + SelectedType.Error + " 预览保留上次有效参数。"; return; }
        PreviewConfiguration = SelectedType.Snapshot(); PreviewSeries = SelectedType.PreviewData();
        Message = SelectedType.IsDirty ? "预览当前草稿 · 保存后更新引用此类型的实际图表。" : "已保存 · 实际图表使用此类型参数和自己的测量数据。";
    }
    private bool CanSave() => CanEdit && SelectedType?.IsDirty == true && SelectedType.Error.Length == 0;
    private bool HasType() => CanEdit && SelectedType is not null;
    private bool HasAxis() => HasType() && SelectedAxis is not null;
    private bool HasSeries() => HasType() && SelectedSeries is not null;
    private void RefreshCommands()
    {
        SaveCommand.NotifyCanExecuteChanged(); NewTypeCommand.NotifyCanExecuteChanged(); CopyTypeCommand.NotifyCanExecuteChanged(); RenameTypeCommand.NotifyCanExecuteChanged(); DiscardCommand.NotifyCanExecuteChanged();
        AddAxisCommand.NotifyCanExecuteChanged(); DeleteAxisCommand.NotifyCanExecuteChanged(); AddSeriesCommand.NotifyCanExecuteChanged(); DeleteSeriesCommand.NotifyCanExecuteChanged(); CopySeriesCommand.NotifyCanExecuteChanged(); ExportCommand.NotifyCanExecuteChanged();
        OpenInspectorCommand.NotifyCanExecuteChanged(); OpenUsageCommand.NotifyCanExecuteChanged(); SaveUsageCommand.NotifyCanExecuteChanged();
    }
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave()) return; var type = SelectedType!; IsBusy = true; ErrorMessage = "";
        try { var saved = await Store.SaveAsync(type.Snapshot()); type.AcceptSaved(saved); TypeView.Refresh(); RaisePropertyChanged(nameof(UsageSummary)); Message = $"已保存 {type.Name} · v{saved.Revision}，引用该配置的图表已收到更新。"; }
        catch (Exception ex) { ErrorMessage = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }
    [RelayCommand(CanExecute = nameof(CanEdit))] private void NewType() => OpenType("new");
    [RelayCommand(CanExecute = nameof(HasType))] private void CopyType() => OpenType("copy");
    [RelayCommand(CanExecute = nameof(HasType))] private void RenameType() => OpenType("rename");
    private void OpenType(string mode)
    {
        IsMoreOpen = false;
        if (mode == "copy" && SelectedType!.Error.Length > 0) { ErrorMessage = "请先修正当前类型参数。"; return; }
        _typeDialogMode = mode; TypeDialogTitle = mode == "rename" ? "重命名类型" : mode == "copy" ? "复制为新类型" : "新增曲线类型";
        SelectedTemplate = "EMPTY"; RaisePropertyChanged(nameof(IsNewType));
        TypeName = mode == "rename" ? SelectedType!.Name : mode == "copy" ? SelectedType!.Name + " 副本" : "";
        TypeId = mode == "rename" ? SelectedType!.ConfigId : mode == "copy" ? UniqueId(SelectedType!.ConfigId + "_COPY") : ""; DialogError = ""; RaisePropertyChanged(nameof(IsTypeIdReadOnly)); IsTypeDialogOpen = true;
    }
    private string UniqueId(string prefix) { var id = prefix; var n = 1; while (Types.Any(t => t.ConfigId.Equals(id, StringComparison.OrdinalIgnoreCase))) id = prefix + n++; return id; }
    [RelayCommand]
    private void ConfirmType()
    {
        var id = TypeId.Trim().ToUpperInvariant(); var name = TypeName.Trim();
        if (!PlotConfigurationRules.ValidId(id) || name.Length is < 1 or > 60) { DialogError = "请输入有效的配置 ID 和 1–60 字的名称。"; return; }
        if (_typeDialogMode == "rename") SelectedType!.Name = name;
        else
        {
            if (Types.Count >= 100 || Types.Any(t => t.ConfigId.Equals(id, StringComparison.OrdinalIgnoreCase))) { DialogError = "配置 ID 已存在，或已达到类型上限。"; return; }
            var definition = _typeDialogMode == "copy" ? SelectedType!.Snapshot() with { ConfigId = id, Name = name, Title = name, Revision = 0 } : PlotTypeTemplates.Create(id, name, SelectedTemplate);
            var editor = new PlotTypeEditor(definition, true); AddEditor(editor); Search = ""; OnlyDirty = false; SelectedType = editor;
        }
        IsTypeDialogOpen = false; RefreshCommands();
    }
    [RelayCommand] private void CloseDialogs() { IsTypeDialogOpen = false; IsDeleteAxisOpen = false; IsDiscardOpen = false; IsHelpOpen = false; IsColorOpen = false; }
    [RelayCommand] private void CloseOverlays() { CloseDialogs(); IsInspectorOpen = false; IsUsageOpen = false; IsMoreOpen = false; }
    [RelayCommand] private void ToggleMore() => IsMoreOpen = !IsMoreOpen;
    [RelayCommand] private void CloseInspector() { IsInspectorOpen = false; IsColorOpen = false; }
    [RelayCommand(CanExecute = nameof(HasType))] private void OpenInspector(string? tab)
    {
        if (int.TryParse(tab, out var index)) InspectorTab = index;
        IsUsageOpen = false; IsInspectorOpen = true; IsMoreOpen = false;
    }
    [RelayCommand(CanExecute = nameof(CanEdit))] private void OpenUsage()
    {
        IsInspectorOpen = false; IsMoreOpen = false; UsageError = "";
        _bindingsRevision = Store.BindingsRevision;
        SavedTypeChoices = new[] { new PlotChoice<string>("", "基础样式（不引用配置）") }.Concat(Store.GetAll().Select(t => new PlotChoice<string>(t.ConfigId, $"{t.Name} · {t.ConfigId}"))).ToArray();
        UsageBindings.Clear();
        foreach (var usage in PlotUsage.All) UsageBindings.Add(new(usage, Store.Find(Store.ResolveUsage(usage.Key))?.ConfigId ?? ""));
        IsUsageOpen = true;
    }
    [RelayCommand(CanExecute = nameof(CanEdit))] private async Task SaveUsageAsync()
    {
        IsBusy = true; UsageError = "";
        try
        {
            await Store.SaveUsageBindingsAsync(UsageBindings.ToDictionary(u => u.Key, u => u.ConfigId), _bindingsRevision);
            RaisePropertyChanged(nameof(UsageSummary)); IsUsageOpen = false; Message = "图表应用关系已保存，首页及对比图已更新。";
        }
        catch(Exception ex) { UsageError = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }
    [RelayCommand] private void CloseUsage() => IsUsageOpen = false;
    [RelayCommand(CanExecute = nameof(HasType))] private void Discard() { IsMoreOpen = false; IsDiscardOpen = true; }
    [RelayCommand]
    private void ConfirmDiscard()
    {
        if (SelectedType is not { } type) return; var saved = Store.Find(type.ConfigId);
        if (saved is null) { type.EditedEvent -= OnEdited; Types.Remove(type); SelectedType = Types.FirstOrDefault(); }
        else { type.Restore(saved); type.AcceptSaved(saved); SelectedAxis = type.Axes.FirstOrDefault(); SelectedSeries = type.Series.FirstOrDefault(); InspectorTab = 0; UpdatePreview(); }
        IsDiscardOpen = false; TypeView.Refresh(); RefreshCommands();
    }
    [RelayCommand(CanExecute = nameof(HasType))]
    private void AddAxis(string direction)
    {
        var type = SelectedType!; if (type.Axes.Count >= 100) { ErrorMessage = "最多 100 根坐标轴。"; return; }
        var isX = direction == "X"; var prefix = isX ? "x" : "y"; var n = 1; while (type.Axes.Any(a => a.Id == prefix + n)) n++;
        var axis = new PlotAxisEditor(new() { Id = prefix + n, Direction = isX ? PlotAxisDirection.X : PlotAxisDirection.Y, Position = isX ? PlotAxisPosition.Bottom : (n % 2 == 0 ? PlotAxisPosition.Right : PlotAxisPosition.Left), Title = $"{direction} 轴 {n}", Grid = false });
        type.Axes.Add(axis); SelectedAxis = axis; OpenInspector("0");
    }
    [RelayCommand] private void SelectAxis(PlotAxisEditor? axis) { SelectedAxis = axis; OpenInspector("0"); }
    [RelayCommand] private void SelectSeries(PlotSeriesEditor? series) { SelectedSeries = series; OpenInspector("1"); }
    [RelayCommand(CanExecute = nameof(HasAxis))]
    private void DeleteAxis()
    {
        var type = SelectedType!; var a = SelectedAxis!;
        if (!type.Series.Any(s => s.XAxisId == a.Id || s.YAxisId == a.Id)) { RemoveAxis(); return; }
        if (!ReplacementAxes.Any()) { ErrorMessage = "此轴仍被 Series 使用。请先添加同方向的替代轴，或删除绑定的 Series。"; return; }
        ReplacementAxis = ReplacementAxes.First(); RaisePropertyChanged(nameof(ReplacementAxes)); IsDeleteAxisOpen = true;
    }
    [RelayCommand]
    private void ConfirmDeleteAxis()
    {
        if (SelectedType is null || SelectedAxis is null || ReplacementAxis is null || !ReplacementAxes.Contains(ReplacementAxis)) return;
        foreach (var s in SelectedType.Series) { if (s.XAxisId == SelectedAxis.Id) s.XAxisId = ReplacementAxis.Id; if (s.YAxisId == SelectedAxis.Id) s.YAxisId = ReplacementAxis.Id; }
        RemoveAxis(); IsDeleteAxisOpen = false;
    }
    private void RemoveAxis() { SelectedType!.Axes.Remove(SelectedAxis!); SelectedAxis = SelectedType.Axes.FirstOrDefault(); UpdatePreview(); }
    private bool CanAddSeries() => HasType() && SelectedType!.XAxes.Any() && SelectedType.YAxes.Any();
    [RelayCommand(CanExecute = nameof(CanAddSeries))]
    private void AddSeries()
    {
        var type = SelectedType!; if (type.Series.Count >= 100) return; var n = 1; while (type.Series.Any(s => s.Id == "s" + n)) n++;
        var item = new PlotSeriesEditor(new() { Id = "s" + n, Name = "曲线 " + n, SourceKey = "curve" + n, XAxisId = type.XAxes.First().Id, YAxisId = type.YAxes.First().Id, Color = n % 2 == 0 ? "#69C7AD" : "#A6AEF5" }); type.Series.Add(item); SelectedSeries = item; OpenInspector("1");
    }
    [RelayCommand(CanExecute = nameof(HasSeries))] private void DeleteSeries() { SelectedType!.Series.Remove(SelectedSeries!); SelectedSeries = SelectedType.Series.FirstOrDefault(); }
    [RelayCommand(CanExecute = nameof(HasSeries))]
    private void CopySeries()
    {
        if (SelectedSeries!.Error.Length > 0) { ErrorMessage = "请先修正当前 Series 参数。"; return; }
        var type = SelectedType!; if (type.Series.Count >= 100) return; var n = 1; while (type.Series.Any(s => s.Id == "s" + n)) n++;
        var item = new PlotSeriesEditor(SelectedSeries!.Snapshot() with { Id = "s" + n, Name = SelectedSeries.Name[..Math.Min(55, SelectedSeries.Name.Length)] + " 副本" }); type.Series.Add(item); SelectedSeries = item;
    }
    [RelayCommand] private void OpenColor(string target) { _colorTarget = target; ColorDraft = (target == "axis" ? SelectedAxis?.Color : SelectedSeries?.Color) ?? "#A6AEF5"; IsColorOpen = true; }
    [RelayCommand] private void ConfirmColor() { if (PlotConfigurationRules.ValidColor(ColorDraft)) { if (_colorTarget == "axis" && SelectedAxis is not null) SelectedAxis.Color = ColorDraft; else if (SelectedSeries is not null) SelectedSeries.Color = ColorDraft; } IsColorOpen = false; }
    [RelayCommand] private void Zoom(string action) => ViewportRequest = new(++_viewportSequence, action == "in" ? .8 : action == "out" ? 1.25 : 0);
    [RelayCommand] private void Help() { IsMoreOpen = false; IsHelpOpen = true; }
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ExportAsync()
    {
        IsMoreOpen = false;
        try { if (await PlotConfigurationExport.ExportAsync(Store.Snapshot())) Message = "已导出类型及应用关系；草稿和测量数据不包含在文件中。"; }
        catch (Exception ex) { ErrorMessage = "导出失败：" + ex.GetBaseException().Message; }
    }
    public bool IsNavigationTarget(NavigationContext context) => true;
    public void OnNavigatedTo(NavigationContext context) { }
    public void OnNavigatedFrom(NavigationContext context) => CloseOverlays();
}
