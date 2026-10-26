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
using BarChip.View.Store;

namespace BarChip.View.ViewModels;

/// <summary>公共类型编辑器，不接收工位参数，不持有 ScottPlot 控件。</summary>
public partial class CurvilinearViewModel : BindableBase, INavigationAware, IModelDraft
{
    private bool _initialized;
    private string _typeDialogMode = "new", _colorTarget = "axis";
    private int _viewportSequence;
    private readonly ActionCatalog _actionCatalog;
    public CurvilinearViewModel(AppContext context, FlowEditorServices? flowServices = null)
    {
        Store = context.PlotTypes;
        context.RegisterModelDraft(this);
        _actionCatalog = flowServices?.Catalog ?? Store.ActionCatalog;
        Store.ActionCatalog = _actionCatalog;
        TypeView = CollectionViewSource.GetDefaultView(Types);
        TypeView.Filter = o => o is PlotTypeEditor t && (!OnlyDirty || t.IsDirty) && (string.IsNullOrWhiteSpace(Search) || t.Name.Contains(Search, StringComparison.OrdinalIgnoreCase));
        ActionChoiceView = CollectionViewSource.GetDefaultView(ActionChoices);
        ActionChoiceView.Filter = o => o is not PlotActionChoice choice || string.IsNullOrWhiteSpace(ActionSearch)
            || $"{choice.Id} {choice.Name}".Contains(ActionSearch, StringComparison.OrdinalIgnoreCase);
    }
    public PlotTypeConfigurationService Store { get; }
    public bool HasUnsavedChanges => Types.Any(type => type.IsDirty);

    public async Task SavePendingAsync()
    {
        foreach (var type in Types.Where(type => type.IsDirty).ToArray())
        {
            if (type.Error.Length > 0) throw new InvalidOperationException($"曲线类型“{type.Name}”配置无效：{type.Error}");
            var saved = await Store.SaveAsync(type.Snapshot());
            type.AcceptSaved(saved);
        }
        TypeView.Refresh();
        RefreshCommands();
    }

    public async Task ReloadForModelAsync()
    {
        await Store.InitializeAsync();
        foreach (var type in Types) type.EditedEvent -= OnEdited;
        Types.Clear();
        foreach (var type in Store.GetAll()) AddEditor(new(type));
        _initialized = true;
        SelectedType = Types.FirstOrDefault();
        CloseDialogs();
        TypeView.Refresh();
        RaisePropertyChanged(nameof(CanEdit));
        RefreshCommands();
    }
    public ObservableCollection<PlotTypeEditor> Types { get; } = new();
    public ICollectionView TypeView { get; }
    public string Search { get; set { if (SetProperty(ref field, value)) TypeView.Refresh(); } } = "";
    public bool OnlyDirty { get; set { if (SetProperty(ref field, value)) TypeView.Refresh(); } }
    public bool IsBusy { get; private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(CanEdit)); RefreshCommands(); } } }
    public bool CanEdit => _initialized && !IsBusy;
    public string Message { get; private set => SetProperty(ref field, value); } = "正在加载公共曲线类型…";
    public string ErrorMessage { get; private set { if(SetProperty(ref field, value)) RaisePropertyChanged(nameof(Notice)); } } = "";
    public string Notice => ErrorMessage.Length > 0 ? ErrorMessage : SelectedType?.Error ?? "";
    public PlotTypeEditor? SelectedType { get; set { if (SetProperty(ref field, value)) { SelectedAxis = value?.Axes.FirstOrDefault(); SelectedSeries = value?.Series.FirstOrDefault(); InspectorTab = 0; IsInspectorOpen = false; RefreshActionChoices(); UpdatePreview(); RefreshCommands(); RaisePropertyChanged(nameof(ActionSummary)); } } }
    public PlotAxisEditor? SelectedAxis { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(AxisBindings)); RefreshCommands(); } } }
    public PlotSeriesEditor? SelectedSeries { get; set { if (SetProperty(ref field, value)) { if (value is not null) InspectorTab = 1; RefreshCommands(); } } }
    public int InspectorTab { get; set => SetProperty(ref field, value); }
    public bool IsInspectorOpen { get; set => SetProperty(ref field, value); }
    public string ActionSearch { get; set { if (SetProperty(ref field, value)) ActionChoiceView.Refresh(); } } = "";
    public ObservableCollection<PlotActionChoice> ActionChoices { get; } = new();
    public ICollectionView ActionChoiceView { get; }
    public IEnumerable<PlotActionChoice> AssociatedActions => ActionChoices.Where(c => c.IsAssociated);
    public bool IsActionPickerOpen { get; set => SetProperty(ref field, value); }
    [RelayCommand] private void PickActions() { ActionSearch = ""; RefreshActionChoices(); IsActionPickerOpen = true; }
    [RelayCommand] private void CloseActionPicker() => IsActionPickerOpen = false;
    [RelayCommand] private void RemoveAction(PlotActionChoice choice) => choice.IsAssociated = false;
    public string ActionCatalogSummary => $"已扫描 {_actionCatalog.Actions.Count(action => !action.IsBoundary)} 个 Action Key，按需选择采集来源";
    public string ActionCatalogDiagnostics => _actionCatalog is null ? "" : string.Join(Environment.NewLine, _actionCatalog.Diagnostics);
    public string ActionSummary => SelectedType is null || SelectedType.ActionIds.Count == 0
        ? "未关联 Action Key"
        : string.Join(" · ", SelectedType.ActionIds.Take(3).Select(ChartKeyName))
            + (SelectedType.ActionIds.Count > 3 ? $" +{SelectedType.ActionIds.Count - 3}" : "");
    public string AxisBindings => SelectedType is null || SelectedAxis is null ? "" : string.Join("、", SelectedType.Series.Where(s => s.XAxisId == SelectedAxis.Id || s.YAxisId == SelectedAxis.Id).Select(s => s.Name));
    public PlotTypeDefinition? PreviewConfiguration { get; private set => SetProperty(ref field, value); }
    public IReadOnlyList<OperationCurveSeries> PreviewSeries { get; private set => SetProperty(ref field, value); } = Array.Empty<OperationCurveSeries>();
    public PlotViewportRequest? ViewportRequest { get; private set => SetProperty(ref field, value); }
    public bool IsTypeDialogOpen { get; private set => SetProperty(ref field, value); }
    public string TypeDialogTitle { get; private set => SetProperty(ref field, value); } = "";
    public string TypeName { get; set => SetProperty(ref field, value); } = "";
    public string DialogError { get; private set => SetProperty(ref field, value); } = "";
    public bool IsDeleteAxisOpen { get; private set => SetProperty(ref field, value); }
    public bool IsDiscardOpen { get; private set => SetProperty(ref field, value); }
    public bool IsHelpOpen { get; set => SetProperty(ref field, value); }
    public IEnumerable<PlotAxisEditor> ReplacementAxes => SelectedType?.Axes.Where(a => a.Direction == SelectedAxis?.Direction && a.Id != SelectedAxis.Id) ?? Enumerable.Empty<PlotAxisEditor>();
    public PlotAxisEditor? ReplacementAxis { get; set => SetProperty(ref field, value); }
    public bool IsColorOpen { get; set => SetProperty(ref field, value); }
    public string ColorDraft { get; set => SetProperty(ref field, value); } = "#A6AEF5";
    public static IReadOnlyList<PlotChoice<PlotLegendPosition>> LegendPositions { get; } = [new(PlotLegendPosition.TopLeft, "左上"), new(PlotLegendPosition.TopRight, "右上"), new(PlotLegendPosition.BottomLeft, "左下"), new(PlotLegendPosition.BottomRight, "右下")];
    public static IReadOnlyList<PlotChoice<PlotAxisTitleDisplay>> AxisTitleDisplays { get; } = [new(PlotAxisTitleDisplay.AlongAxis, "沿轴竖排"), new(PlotAxisTitleDisplay.HorizontalAbove, "轴上方横排")];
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
    private void OnEdited(object? sender, EventArgs e) { ErrorMessage = ""; TypeView.Refresh(); if (ReferenceEquals(sender, SelectedType)) { RaisePropertyChanged(nameof(ActionSummary)); UpdatePreview(); } RefreshCommands(); }
    private void RefreshActionChoices()
    {
        ActionChoices.Clear();
        if (SelectedType is null) return;
        var actions = _actionCatalog.Actions.Where(action => !action.IsBoundary).ToArray();
        foreach (var action in actions)
        {
            var owner = Types.FirstOrDefault(type => type != SelectedType && type.ActionIds.Contains(action.Id, StringComparer.Ordinal));
            ActionChoices.Add(new(action.Id, action.Name, true, SelectedType.ActionIds.Contains(action.Id, StringComparer.Ordinal), owner?.Name ?? "",
                (choice, associated) => SetActionAssociation(choice, associated)));
        }
        foreach (var id in SelectedType.ActionIds.Where(id => actions.All(action => action.Id != id)))
            ActionChoices.Add(new(id, id, false, true, "", (choice, associated) => SetActionAssociation(choice, associated)));
        ActionChoiceView.Refresh();
        RaisePropertyChanged(nameof(AssociatedActions));
    }
    private string ChartKeyName(string key)
    {
        var names = _actionCatalog.Actions.Where(action => action.Id == key).Select(action => action.Name).ToArray();
        return names.Length == 0 ? key : string.Join(" / ", names);
    }
    private void SetActionAssociation(PlotActionChoice choice, bool associated)
    {
        if (SelectedType is null) return;
        var owner = Types.FirstOrDefault(type => type != SelectedType && type.ActionIds.Contains(choice.Id, StringComparer.Ordinal));
        if (associated && owner is not null)
        {
            ErrorMessage = $"{choice.Id} 已关联到“{owner.Name}”，请先解除原关联。";
            choice.SetAssociation(false);
            return;
        }
        if (associated && !SelectedType.ActionIds.Contains(choice.Id, StringComparer.Ordinal)) SelectedType.ActionIds.Add(choice.Id);
        else if (!associated && SelectedType.ActionIds.Contains(choice.Id, StringComparer.Ordinal)) SelectedType.ActionIds.Remove(choice.Id);
        RaisePropertyChanged(nameof(ActionSummary));
        RaisePropertyChanged(nameof(AssociatedActions));
    }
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
    private bool CanDiscard() => HasType() && SelectedType!.IsDirty;
    private bool HasAxis() => HasType() && SelectedAxis is not null;
    private bool CanDeleteAxis(PlotAxisEditor? axis) => HasType() && (axis ?? SelectedAxis) is { } target && SelectedType!.Axes.Contains(target);
    private bool CanEditSeries(PlotSeriesEditor? series) => HasType() && (series ?? SelectedSeries) is { } target && SelectedType!.Series.Contains(target);
    private void RefreshCommands()
    {
        SaveCommand.NotifyCanExecuteChanged(); NewTypeCommand.NotifyCanExecuteChanged(); CopyTypeCommand.NotifyCanExecuteChanged(); RenameTypeCommand.NotifyCanExecuteChanged(); DiscardCommand.NotifyCanExecuteChanged();
        AddAxisCommand.NotifyCanExecuteChanged(); DeleteAxisCommand.NotifyCanExecuteChanged(); AddSeriesCommand.NotifyCanExecuteChanged(); DeleteSeriesCommand.NotifyCanExecuteChanged(); CopySeriesCommand.NotifyCanExecuteChanged(); ExportCommand.NotifyCanExecuteChanged();
        CopyAxisCommand.NotifyCanExecuteChanged(); ImportCommand.NotifyCanExecuteChanged();
        OpenInspectorCommand.NotifyCanExecuteChanged();
    }
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave()) return; var type = SelectedType!; IsBusy = true; ErrorMessage = "";
        try { var saved = await Store.SaveAsync(type.Snapshot()); type.AcceptSaved(saved); TypeView.Refresh(); RaisePropertyChanged(nameof(ActionSummary)); Message = $"已保存 {type.Name} · v{saved.Revision}，新配置将在空闲时应用，运行和历史保留本次快照。"; }
        catch (Exception ex) { ErrorMessage = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }
    [RelayCommand(CanExecute = nameof(CanEdit))] private void NewType() => OpenType("new");
    [RelayCommand(CanExecute = nameof(HasType))] private void CopyType() => OpenType("copy");
    [RelayCommand(CanExecute = nameof(HasType))] private void RenameType() => OpenType("rename");
    private void OpenType(string mode)
    {

        if (mode == "copy" && SelectedType!.Error.Length > 0) { ErrorMessage = "请先修正当前类型参数。"; return; }
        _typeDialogMode = mode; TypeDialogTitle = mode == "rename" ? "重命名类型" : mode == "copy" ? "复制为新类型" : "新增曲线类型";
        TypeName = mode == "rename" ? SelectedType!.Name : mode == "copy" ? SelectedType!.Name + " 副本" : "";
        DialogError = ""; IsTypeDialogOpen = true;
    }
    private string NewConfigId()
    {
        string id;
        do { id = $"plot-{Guid.NewGuid():N}"; }
        while (Types.Any(type => type.ConfigId.Equals(id, StringComparison.OrdinalIgnoreCase)) || Store.Find(id) is not null);
        return id;
    }
    [RelayCommand]
    private void ConfirmType()
    {
        var name = TypeName.Trim();
        if (name.Length is < 1 or > 60) { DialogError = "请输入 1–60 字的类型名称。"; return; }
        if (_typeDialogMode == "rename") SelectedType!.Name = name;
        else
        {
            if (Types.Count >= 100) { DialogError = "已达到类型上限。"; return; }
            var id = NewConfigId();
            var definition = _typeDialogMode == "copy"
                ? SelectedType!.Snapshot() with { ConfigId = id, Name = name, Title = name, Revision = 0, ActionIds = [] }
                : new PlotTypeDefinition { ConfigId = id, Name = name, Title = name };
            var editor = new PlotTypeEditor(definition, true); AddEditor(editor); Search = ""; OnlyDirty = false; SelectedType = editor;
        }
        IsTypeDialogOpen = false; RefreshCommands();
    }
    [RelayCommand] private void CloseDialogs() { IsTypeDialogOpen = false; IsDeleteAxisOpen = false; IsDiscardOpen = false; IsHelpOpen = false; IsColorOpen = false; IsActionPickerOpen = false; }
    [RelayCommand] private void CloseOverlays()
    {
        if (IsActionPickerOpen || IsTypeDialogOpen || IsDeleteAxisOpen || IsDiscardOpen || IsHelpOpen || IsColorOpen) { CloseDialogs(); return; }
        IsInspectorOpen = false;
    }
    [RelayCommand] private void CloseInspector() { IsInspectorOpen = false; IsColorOpen = false; }
    [RelayCommand(CanExecute = nameof(HasType))] private void OpenInspector(string? tab)
    {
        if (int.TryParse(tab, out var index)) InspectorTab = index;
        IsInspectorOpen = true;
        if (InspectorTab == 3) RefreshActionChoices();
    }
    [RelayCommand(CanExecute = nameof(CanDiscard))] private void Discard() { IsDiscardOpen = true; }
    [RelayCommand]
    private void ConfirmDiscard()
    {
        if (SelectedType is not { } type) return; var saved = Store.Find(type.ConfigId);
        if (saved is null) { type.EditedEvent -= OnEdited; Types.Remove(type); SelectedType = Types.FirstOrDefault(); }
        else { type.Restore(saved); type.AcceptSaved(saved); SelectedAxis = type.Axes.FirstOrDefault(); SelectedSeries = type.Series.FirstOrDefault(); InspectorTab = 0; UpdatePreview(); }
        RefreshActionChoices(); RaisePropertyChanged(nameof(ActionSummary));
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
    [RelayCommand(CanExecute = nameof(HasAxis))]
    private void CopyAxis()
    {
        if (SelectedAxis!.Error.Length > 0 || SelectedType!.Axes.Count >= 100) return;
        var source = SelectedAxis.Snapshot();
        var prefix = source.Direction == PlotAxisDirection.X ? "x" : "y";
        var number = 1; while (SelectedType.Axes.Any(a => a.Id == prefix + number)) number++;
        var copy = new PlotAxisEditor(source with { Id = prefix + number, Title = source.Title[..Math.Min(55, source.Title.Length)] + " 副本" });
        SelectedType.Axes.Add(copy); SelectedAxis = copy; OpenInspector("0");
    }
    [RelayCommand] private void RefreshSources() { RefreshActionChoices(); RaisePropertyChanged(nameof(ActionSummary)); }
    [RelayCommand] private void SelectAxis(PlotAxisEditor? axis) { SelectedAxis = axis; OpenInspector("0"); }
    [RelayCommand] private void SelectSeries(PlotSeriesEditor? series) { SelectedSeries = series; OpenInspector("1"); }
    [RelayCommand(CanExecute = nameof(CanDeleteAxis))]
    private void DeleteAxis(PlotAxisEditor? axis)
    {
        axis ??= SelectedAxis;
        if (!CanDeleteAxis(axis)) return;
        var type = SelectedType!; var a = axis!;
        if (!type.Series.Any(s => s.XAxisId == a.Id || s.YAxisId == a.Id)) { RemoveAxis(a); return; }
        SelectedAxis = a;
        if (!ReplacementAxes.Any()) { ErrorMessage = "此轴仍被 Series 使用。请先添加同方向的替代轴，或删除绑定的 Series。"; return; }
        ReplacementAxis = ReplacementAxes.First(); RaisePropertyChanged(nameof(ReplacementAxes)); IsDeleteAxisOpen = true;
    }
    [RelayCommand]
    private void ConfirmDeleteAxis()
    {
        if (SelectedType is null || SelectedAxis is null || ReplacementAxis is null || !ReplacementAxes.Contains(ReplacementAxis)) return;
        foreach (var s in SelectedType.Series) { if (s.XAxisId == SelectedAxis.Id) s.XAxisId = ReplacementAxis.Id; if (s.YAxisId == SelectedAxis.Id) s.YAxisId = ReplacementAxis.Id; }
        RemoveAxis(SelectedAxis); IsDeleteAxisOpen = false;
    }
    private void RemoveAxis(PlotAxisEditor axis)
    {
        SelectedType!.Axes.Remove(axis);
        if (SelectedAxis == axis) SelectedAxis = SelectedType.Axes.FirstOrDefault();
        UpdatePreview();
    }
    private bool CanAddSeries() => HasType() && SelectedType!.XAxes.Any() && SelectedType.YAxes.Any();
    [RelayCommand(CanExecute = nameof(CanAddSeries))]
    private void AddSeries()
    {
        var type = SelectedType!; if (type.Series.Count >= 100) return; var n = 1; while (type.Series.Any(s => s.Id == "s" + n)) n++;
        var item = new PlotSeriesEditor(new() { Id = "s" + n, Name = "曲线 " + n, SourceKey = "curve" + n, XAxisId = type.XAxes.First().Id, YAxisId = type.YAxes.First().Id, Color = n % 2 == 0 ? "#69C7AD" : "#A6AEF5" }); type.Series.Add(item); SelectedSeries = item; OpenInspector("1");
    }
    [RelayCommand(CanExecute = nameof(CanEditSeries))]
    private void DeleteSeries(PlotSeriesEditor? series)
    {
        series ??= SelectedSeries;
        if (!CanEditSeries(series)) return;
        var wasSelected = SelectedSeries == series;
        SelectedType!.Series.Remove(series!);
        if (wasSelected) SelectedSeries = SelectedType.Series.FirstOrDefault();
    }
    [RelayCommand(CanExecute = nameof(CanEditSeries))]
    private void CopySeries(PlotSeriesEditor? series)
    {
        series ??= SelectedSeries;
        if (!CanEditSeries(series)) return;
        if (series!.Error.Length > 0) { ErrorMessage = "请先修正此 Series 参数。"; return; }
        var type = SelectedType!; if (type.Series.Count >= 100) return; var n = 1; while (type.Series.Any(s => s.Id == "s" + n)) n++;
        var item = new PlotSeriesEditor(series.Snapshot() with { Id = "s" + n, Name = series.Name[..Math.Min(55, series.Name.Length)] + " 副本" }); type.Series.Add(item); SelectedSeries = item;
    }
    [RelayCommand] private void OpenColor(string target) { _colorTarget = target; ColorDraft = (target == "axis" ? SelectedAxis?.Color : SelectedSeries?.Color) ?? "#A6AEF5"; IsColorOpen = true; }
    [RelayCommand] private void ConfirmColor() { if (PlotConfigurationRules.ValidColor(ColorDraft)) { if (_colorTarget == "axis" && SelectedAxis is not null) SelectedAxis.Color = ColorDraft; else if (SelectedSeries is not null) SelectedSeries.Color = ColorDraft; } IsColorOpen = false; }
    [RelayCommand] private void Zoom(string action) => ViewportRequest = new(++_viewportSequence, action == "in" ? .8 : action == "out" ? 1.25 : 0);
    [RelayCommand] private void Help() { IsHelpOpen = true; }
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ExportAsync()
    {

        try { if (await PlotConfigurationExport.ExportAsync(Store.Snapshot())) Message = "已导出曲线类型、坐标轴、Series 和 Action 关联；不包含草稿和测量数据。"; }
        catch (Exception ex) { ErrorMessage = "导出失败：" + ex.GetBaseException().Message; }
    }
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ImportAsync()
    {

        if (Types.Any(t => t.IsDirty)) { ErrorMessage = "请先保存草稿，或在图表属性中放弃修改，再导入配置库。"; return; }
        try
        {
            var library = await PlotConfigurationExport.ReadImportAsync();
            if (library is null) return;
            IsBusy = true;
            await Store.ImportAsync(library);
            foreach (var type in Store.GetAll().Where(t => Types.All(e => e.ConfigId != t.ConfigId))) AddEditor(new(type));
            SelectedType ??= Types.FirstOrDefault(); RefreshActionChoices();
            Message = "配置库已导入。"; ErrorMessage = "";
        }
        catch (Exception ex) { ErrorMessage = "导入失败：" + ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }
    public bool IsNavigationTarget(NavigationContext context) => true;
    public void OnNavigatedTo(NavigationContext context) { }
    public void OnNavigatedFrom(NavigationContext context) { CloseDialogs(); IsInspectorOpen = false; }
}
