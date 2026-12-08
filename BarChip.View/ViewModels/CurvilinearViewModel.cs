using BarChip.Flow.Metadata;
using BarChip.Flow.Operation;
using BarChip.Flow.Runtime;
using BarChip.View.Services.Plots;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BarChip.PermissionControl;
using BarChip.Share.Services;
using BarChip.View.Models;
using BarChip.View.Models.Plots;
using BarChip.View.Store;
using BarChip.View.ViewModels.Plots;
using CommunityToolkit.Mvvm.Input;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 按工位编辑曲线类型；导航复用页面并保留各工位草稿。
/// </summary>
public partial class CurvilinearViewModel : StationPageViewModel, IModelDraft, IModelDraftCheckpoint
{
    private bool _initialized;
    private string _typeDialogMode = "new", _colorTarget = "axis";
    private int _viewportSequence;
    private readonly ActionCatalog _actionCatalog;
    private readonly INotificationService _notifications;
    /// <summary>
    /// 初始化 CurvilinearViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    /// <param name="notifications">消息提示服务。</param>
    /// <param name="flowServices">流程编辑与执行服务。</param>
    public CurvilinearViewModel(AppContext context, INotificationService notifications, FlowRuntimeServices? flowServices = null) : base(context)
    {
        _context = context;
        _notifications = notifications;
        System.Windows.WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
        context.RegisterModelDraft(this);
        _actionCatalog = flowServices?.Catalog ?? new ActionCatalog(typeof(CurvilinearViewModel).Assembly, typeof(OperationRunData).Assembly);
        TypeView = CollectionViewSource.GetDefaultView(Types);
        TypeView.Filter = o => o is PlotTypeEditorViewModel t && (!OnlyDirty || t.IsDirty) && (string.IsNullOrWhiteSpace(Search) || t.Name.Contains(Search, StringComparison.OrdinalIgnoreCase));
        ActionChoiceView = CollectionViewSource.GetDefaultView(ActionChoices);
        ActionChoiceView.Filter = o => o is not PlotActionChoiceViewModel choice || string.IsNullOrWhiteSpace(ActionSearch)
            || $"{choice.Id} {choice.Name}".Contains(ActionSearch, StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>
    /// 类型集合。
    /// </summary>
    public ObservableCollection<PlotTypeEditorViewModel> Types { get; } = new();
    /// <summary>
    /// 曲线类型列表视图。
    /// </summary>
    public ICollectionView TypeView { get; }
    /// <summary>
    /// 搜索文本。
    /// </summary>
    public string Search { get; set { if (SetProperty(ref field, value)) TypeView.Refresh(); } } = "";
    /// <summary>
    /// 是否仅显示有修改的条目。
    /// </summary>
    public bool OnlyDirty { get; set { if (SetProperty(ref field, value)) TypeView.Refresh(); } }
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy { get; private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(CanEdit)); RefreshCommands(); } } }
    /// <summary>
    /// 是否允许编辑。
    /// </summary>
    public bool CanEdit => Station is not null && _initialized && !IsBusy && PermissionSession.Current.CanAccess("Test.Parameters.Curves");
    /// <summary>
    /// 在权限变化后刷新可见内容和命令状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void AccessChanged(object? sender, EventArgs e) { RaisePropertyChanged(nameof(CanEdit)); RefreshCommands(); }
    /// <summary>
    /// 提示或日志消息。
    /// </summary>
    public string Message { get; private set => SetProperty(ref field, value); } = Language.LangService.Instance.GetValue("UiSelectAStationToConfigureChartAxes");
    /// <summary>
    /// 错误说明。
    /// </summary>
    public string ErrorMessage { get; private set { if(SetProperty(ref field, value)) RaisePropertyChanged(nameof(Notice)); } } = "";
    /// <summary>
    /// 操作提示。
    /// </summary>
    public string Notice => ErrorMessage.Length > 0 ? ErrorMessage : SelectedType?.Error ?? "";
    /// <summary>
    /// 当前选中的类型。
    /// </summary>
    public PlotTypeEditorViewModel? SelectedType
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            SelectedAxis = value?.Axes.FirstOrDefault();
            SelectedSeries = value?.Series.FirstOrDefault();
            InspectorTab = 0;
            IsInspectorOpen = false;
            IsColorOpen = false;
            PreviewConfiguration = null;
            PreviewSeries = [];
            RefreshActionChoices();
            UpdatePreview();
            RefreshCommands();
            RaisePropertyChanged(nameof(ActionSummary));
        }
    }
    /// <summary>
    /// 当前选中的坐标轴。
    /// </summary>
    public PlotAxisEditorViewModel? SelectedAxis { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(AxisBindings)); RefreshCommands(); } } }
    /// <summary>
    /// 当前选中的曲线系列配置集合。
    /// </summary>
    public PlotSeriesEditorViewModel? SelectedSeries { get; set { if (SetProperty(ref field, value)) { if (value is not null) InspectorTab = 1; RefreshCommands(); } } }
    /// <summary>
    /// 属性检查面板的页签。
    /// </summary>
    public int InspectorTab
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            IsColorOpen = false;
            if (value == OverlapInspectorTab) ShowOverlapPreview = true;
        }
    }
    /// <summary>
    /// 属性检查面板是否打开。
    /// </summary>
    public bool IsInspectorOpen { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// Action 搜索文本。
    /// </summary>
    public string ActionSearch { get; set { if (SetProperty(ref field, value)) ActionChoiceView.Refresh(); } } = "";
    /// <summary>
    /// 可关联的 Action 来源。
    /// </summary>
    public ObservableCollection<PlotActionChoiceViewModel> ActionChoices { get; } = new();
    /// <summary>
    /// 经筛选的 Action 来源视图。
    /// </summary>
    public ICollectionView ActionChoiceView { get; }
    /// <summary>
    /// 已关联的 Action 来源。
    /// </summary>
    public IEnumerable<PlotActionChoiceViewModel> AssociatedActions => ActionChoices.Where(c => c.IsAssociated);
    /// <summary>
    /// 是否打开 Action 来源选择器。
    /// </summary>
    public bool IsActionPickerOpen { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 打开可关联的 Action 来源列表。
    /// </summary>
    [RelayCommand] private void PickActions() { ActionSearch = ""; RefreshActionChoices(); IsActionPickerOpen = true; }
    /// <summary>
    /// 关闭Action 来源选择器。
    /// </summary>
    [RelayCommand] private void CloseActionPicker() => IsActionPickerOpen = false;
    /// <summary>
    /// 移除流程动作。
    /// </summary>
    /// <param name="choice">待处理的选择项。</param>
    [RelayCommand] private void RemoveAction(PlotActionChoiceViewModel choice) => choice.IsAssociated = false;
    /// <summary>
    /// Action 配置摘要。
    /// </summary>
    [Language.LocalizedProperty] public string ActionSummary => SelectedType is null || SelectedType.ActionIds.Count == 0
        ? Language.LangService.Instance.GetValue("UiNoActionKeyLinked")
        : string.Join(" · ", SelectedType.ActionIds.Take(3).Select(ChartKeyName))
            + (SelectedType.ActionIds.Count > 3 ? $" +{SelectedType.ActionIds.Count - 3}" : "");
    /// <summary>
    /// 曲线与坐标轴的绑定关系。
    /// </summary>
    public string AxisBindings => SelectedType is null || SelectedAxis is null ? "" : string.Join("、", SelectedType.Series.Where(s => s.XAxisId == SelectedAxis.Id || s.YAxisId == SelectedAxis.Id).Select(s => s.Name));
    /// <summary>
    /// 预览所使用的曲线配置。
    /// </summary>
    public PlotTypeDefinition? PreviewConfiguration { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 预览用曲线数据。
    /// </summary>
    public IReadOnlyList<OperationCurveSeries> PreviewSeries { get; private set => SetProperty(ref field, value); } = Array.Empty<OperationCurveSeries>();
    /// <summary>
    /// 图表视口调整请求。
    /// </summary>
    public PlotViewportRequest? ViewportRequest { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 曲线类型编辑窗口是否打开。
    /// </summary>
    public bool IsTypeDialogOpen { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 曲线类型编辑窗口标题。
    /// </summary>
    public string TypeDialogTitle { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 类型名称。
    /// </summary>
    public string TypeName { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 对话框错误信息。
    /// </summary>
    public string DialogError { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否显示坐标轴删除确认。
    /// </summary>
    public bool IsDeleteAxisOpen { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示放弃修改确认。
    /// </summary>
    public bool IsDiscardOpen { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示帮助。
    /// </summary>
    public bool IsHelpOpen { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 删除坐标轴时可替代的轴集合。
    /// </summary>
    public IEnumerable<PlotAxisEditorViewModel> ReplacementAxes => SelectedType?.Axes.Where(a => a.Direction == SelectedAxis?.Direction && a.Id != SelectedAxis.Id) ?? Enumerable.Empty<PlotAxisEditorViewModel>();
    /// <summary>
    /// 删除坐标轴时使用的替代轴。
    /// </summary>
    public PlotAxisEditorViewModel? ReplacementAxis { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否打开颜色编辑窗口。
    /// </summary>
    public bool IsColorOpen
    {
        get;
        set
        {
            if (!value) _overlapColorTarget = null;
            SetProperty(ref field, value);
        }
    }
    /// <summary>
    /// 颜色编辑草稿。
    /// </summary>
    public string ColorDraft { get; set => SetProperty(ref field, value); } = "#A6AEF5";
    /// <summary>
    /// 可选图例位置。
    /// </summary>
    public static IReadOnlyList<PlotChoice<PlotLegendPosition>> LegendPositions { get; } = [new(PlotLegendPosition.TopLeft, Language.LangService.Instance.GetValue("UiTopLeft")), new(PlotLegendPosition.TopRight, Language.LangService.Instance.GetValue("UiTopRight")), new(PlotLegendPosition.BottomLeft, Language.LangService.Instance.GetValue("UiBottomLeft")), new(PlotLegendPosition.BottomRight, Language.LangService.Instance.GetValue("UiBottomRight"))];
    /// <summary>
    /// 可选的坐标轴标题显示方式。
    /// </summary>
    public static IReadOnlyList<PlotChoice<PlotAxisTitleDisplay>> AxisTitleDisplays { get; } = [new(PlotAxisTitleDisplay.AlongAxis, Language.LangService.Instance.GetValue("UiAlongAxis")), new(PlotAxisTitleDisplay.HorizontalAbove, Language.LangService.Instance.GetValue("UiHorizontalAboveAxis"))];
    /// <summary>
    /// 可选曲线线型。
    /// </summary>
    public static IReadOnlyList<PlotChoice<PlotLineStyle>> LineStyles { get; } = [new(PlotLineStyle.Solid, Language.LangService.Instance.GetValue("UiSolid")), new(PlotLineStyle.Dash, Language.LangService.Instance.GetValue("UiDashed")), new(PlotLineStyle.Dot, Language.LangService.Instance.GetValue("UiDotted")), new(PlotLineStyle.DashDot, Language.LangService.Instance.GetValue("UiDashDot"))];
    /// <summary>
    /// 可选数据点标记。
    /// </summary>
    public static IReadOnlyList<PlotChoice<PlotMarker>> Markers { get; } = [new(PlotMarker.None, Language.LangService.Instance.GetValue("UiNone")), new(PlotMarker.Circle, Language.LangService.Instance.GetValue("UiCircle")), new(PlotMarker.Square, Language.LangService.Instance.GetValue("UiSquare")), new(PlotMarker.Diamond, Language.LangService.Instance.GetValue("UiDiamond"))];
    /// <summary>
    /// 可选格式。
    /// </summary>
    public static IReadOnlyList<PlotChoice<string>> Formats { get; } = [new("G5", Language.LangService.Instance.GetValue("UiAuto")), new("F0", Language.LangService.Instance.GetValue("UiInteger")), new("F1", Language.LangService.Instance.GetValue("Ui1DecimalPlace")), new("F2", Language.LangService.Instance.GetValue("Ui2DecimalPlaces")), new("F3", Language.LangService.Instance.GetValue("Ui3DecimalPlaces")), new("E2", Language.LangService.Instance.GetValue("UiScientificNotation"))];
    /// <summary>
    /// 区间分段数。
    /// </summary>
    public static IReadOnlyList<PlotChoice<int>> Divisions { get; } = [new(0, Language.LangService.Instance.GetValue("UiHidden")), new(2, Language.LangService.Instance.GetValue("Ui2Divisions")), new(5, Language.LangService.Instance.GetValue("Ui5Divisions")), new(10, Language.LangService.Instance.GetValue("Ui10Divisions"))];

    /// <summary>
    /// 在页面加载后异步初始化内容。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task LoadedAsync()
    {
        if (Station is null || _initialized || IsBusy) return;
        await _context.InitParam;
        OnStationChanged(Station);
    }

    /// <summary>
    /// 添加编辑器。
    /// </summary>
    /// <param name="type">类型。</param>
    private void AddEditor(PlotTypeEditorViewModel type) { Types.Add(type); type.EditedEvent += OnEdited; }
    /// <summary>
    /// 标记当前草稿已修改并刷新预览和命令状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnEdited(object? sender, EventArgs e) { ErrorMessage = ""; TypeView.Refresh(); if (ReferenceEquals(sender, SelectedType)) { RaisePropertyChanged(nameof(ActionSummary)); UpdatePreview(); } RefreshCommands(); }
    /// <summary>
    /// 刷新可关联的 Action 来源。
    /// </summary>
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
            ActionChoices.Add(new(id, Language.LangService.Instance.GetValue("UiMissingAction"), false, true, "", (choice, associated) => SetActionAssociation(choice, associated)));
        ActionChoiceView.Refresh();
        RaisePropertyChanged(nameof(AssociatedActions));
    }
    /// <summary>
    /// 取得 Action 来源键对应的显示名称。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>Action 来源对应的显示名称。</returns>
    private string ChartKeyName(string key)
    {
        var names = _actionCatalog.Actions.Where(action => action.Id == key).Select(action => action.Name).ToArray();
        return names.Length == 0 ? Language.LangService.Instance.GetValue("UiMissingAction") : string.Join(" / ", names);
    }
    /// <summary>
    /// 更新曲线类型与 Action 目录键的关联。
    /// </summary>
    /// <param name="choice">待处理的选择项。</param>
    /// <param name="associated">是否已关联。</param>
    private void SetActionAssociation(PlotActionChoiceViewModel choice, bool associated)
    {
        if (SelectedType is null) return;
        var owner = Types.FirstOrDefault(type => type != SelectedType && type.ActionIds.Contains(choice.Id, StringComparer.Ordinal));
        if (associated && owner is not null)
        {
            ErrorMessage = Language.LangService.Instance.Format("Ui0IsLinkedTo1RemoveTheExistingLink", choice.Id, owner.Name);
            choice.SetAssociation(false);
            return;
        }
        if (associated && !SelectedType.ActionIds.Contains(choice.Id, StringComparer.Ordinal)) SelectedType.ActionIds.Add(choice.Id);
        else if (!associated && SelectedType.ActionIds.Contains(choice.Id, StringComparer.Ordinal)) SelectedType.ActionIds.Remove(choice.Id);
        RaisePropertyChanged(nameof(ActionSummary));
        RaisePropertyChanged(nameof(AssociatedActions));
    }
    /// <summary>
    /// 更新预览数据。
    /// </summary>
    private void UpdatePreview()
    {
        RaisePropertyChanged(nameof(Notice));
        RaisePropertyChanged(nameof(AxisBindings));
        UpdateOverlapSettings();
        if (SelectedType is null)
        {
            PreviewConfiguration = null; PreviewSeries = Array.Empty<OperationCurveSeries>();
            UpdateOverlapPreview();
            Message = Types.Count == 0 ? Language.LangService.Instance.GetValue("UiNoChartConfigurationYetClickAddChartTypeTo") : Language.LangService.Instance.GetValue("UiSelectAChartTypeOrAdjustTheFilters");
            return;
        }
        if (SelectedType.Error.Length > 0)
        {
            UpdateOverlapPreview();
            Message = Language.LangService.Instance.GetValue("UiParametersNeedCorrection") + SelectedType.Error + Language.LangService.Instance.GetValue("UiPreviewRetainsTheLastValidSettings");
            return;
        }
        var configuration = SelectedType.Snapshot();
        PreviewConfiguration = configuration;
        PreviewSeries = PlotTypeEditorViewModel.PreviewData(configuration);
        UpdateOverlapPreview();
        Message = SelectedType.IsDirty ? Language.LangService.Instance.GetValue("UiPreviewCurrentDraftSaveToUpdateChartsUsingThis") : Language.LangService.Instance.GetValue("UiSavedChartsUseTheseSettingsWithTheirOwnMeasurement");
    }
    /// <summary>
    /// 判断当前编辑内容是否允许保存。
    /// </summary>
    /// <returns>当前编辑内容是否允许保存的判断结果。</returns>
    private bool CanSave() => CanEdit && SelectedType?.IsDirty == true && SelectedType.Error.Length == 0;
    /// <summary>
    /// 判断是否具有类型。
    /// </summary>
    /// <returns>具有类型的判断结果。</returns>
    private bool HasType() => CanEdit && SelectedType is not null;
    /// <summary>
    /// 判断当前编辑是否存在可以放弃的修改。
    /// </summary>
    /// <returns>当前编辑是否存在可以放弃的修改的判断结果。</returns>
    private bool CanDiscard() => HasType() && SelectedType!.IsDirty;
    /// <summary>
    /// 判断是否具有坐标轴。
    /// </summary>
    /// <returns>具有坐标轴的判断结果。</returns>
    private bool HasAxis() => HasType() && SelectedAxis is not null;
    /// <summary>
    /// 判断当前坐标轴是否允许删除。
    /// </summary>
    /// <param name="axis">坐标轴。</param>
    /// <returns>当前坐标轴是否允许删除的判断结果。</returns>
    private bool CanDeleteAxis(PlotAxisEditorViewModel? axis) => HasType() && (axis ?? SelectedAxis) is { } target && SelectedType!.Axes.Contains(target);
    /// <summary>
    /// 判断当前是否允许编辑所选 Series。
    /// </summary>
    /// <param name="series">曲线系列配置集合。</param>
    /// <returns>当前是否允许编辑所选 Series的判断结果。</returns>
    private bool CanEditSeries(PlotSeriesEditorViewModel? series) => HasType() && (series ?? SelectedSeries) is { } target && SelectedType!.Series.Contains(target);
    /// <summary>
    /// 刷新命令可执行状态。
    /// </summary>
    private void RefreshCommands()
    {
        SaveCommand.NotifyCanExecuteChanged(); NewTypeCommand.NotifyCanExecuteChanged(); CopyTypeCommand.NotifyCanExecuteChanged(); RenameTypeCommand.NotifyCanExecuteChanged(); DiscardCommand.NotifyCanExecuteChanged();
        AddAxisCommand.NotifyCanExecuteChanged(); DeleteAxisCommand.NotifyCanExecuteChanged(); AddSeriesCommand.NotifyCanExecuteChanged(); DeleteSeriesCommand.NotifyCanExecuteChanged(); CopySeriesCommand.NotifyCanExecuteChanged(); ExportCommand.NotifyCanExecuteChanged();
        CopyAxisCommand.NotifyCanExecuteChanged(); ImportCommand.NotifyCanExecuteChanged();
        DeleteTypeCommand.NotifyCanExecuteChanged();
        OpenInspectorCommand.NotifyCanExecuteChanged();
    }
    /// <summary>
    /// 异步保存当前编辑内容。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave()) return; var type = SelectedType!; IsBusy = true; ErrorMessage = "";
        try { var saved = await Store.SaveAsync(type.Snapshot()); type.AcceptSaved(saved); TypeView.Refresh(); RaisePropertyChanged(nameof(ActionSummary)); Message = Language.LangService.Instance.Format("UiSaved0V1NewSettingsApplyWhenIdle", type.Name, saved.Revision); }
        catch (Exception ex) { ErrorMessage = ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }
    /// <summary>
    /// 开始创建新的曲线类型。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEdit))] private void NewType() => OpenType("new");
    /// <summary>
    /// 复制类型。
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasType))] private void CopyType() => OpenType("copy");
    /// <summary>
    /// 打开当前曲线类型的重命名编辑。
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasType))] private void RenameType() => OpenType("rename");
    /// <summary>
    /// 打开类型。
    /// </summary>
    /// <param name="mode">执行或显示模式。</param>
    private void OpenType(string mode)
    {

        if (mode == "copy" && SelectedType!.Error.Length > 0) { ErrorMessage = Language.LangService.Instance.GetValue("UiCorrectTheCurrentTypeSSettingsFirst"); return; }
        _typeDialogMode = mode; TypeDialogTitle = mode == "rename" ? Language.LangService.Instance.GetValue("UiRenameType") : mode == "copy" ? Language.LangService.Instance.GetValue("UiCopyAsNewType") : Language.LangService.Instance.GetValue("UiAddChartType2");
        TypeName = mode == "rename" ? SelectedType!.Name : mode == "copy" ? SelectedType!.Name + Language.LangService.Instance.GetValue("UiCopy") : "";
        DialogError = ""; IsTypeDialogOpen = true;
    }
    /// <summary>
    /// 生成尚未被使用的曲线类型标识。
    /// </summary>
    /// <returns>当前曲线库中尚未使用的类型标识。</returns>
    private string NewConfigId()
    {
        string id;
        do { id = $"plot-{Guid.NewGuid():N}"; }
        while (Types.Any(type => type.ConfigId.Equals(id, StringComparison.OrdinalIgnoreCase)) || Store.Find(id) is not null);
        return id;
    }
    /// <summary>
    /// 确认类型。
    /// </summary>
    [RelayCommand]
    private void ConfirmType()
    {
        var name = TypeName.Trim();
        if (name.Length is < 1 or > 60) { DialogError = Language.LangService.Instance.GetValue("UiEnterATypeNameWith160Characters"); return; }
        if (_typeDialogMode == "rename") SelectedType!.Name = name;
        else
        {
            if (Types.Count >= 100) { DialogError = Language.LangService.Instance.GetValue("UiTypeLimitReached"); return; }
            var id = NewConfigId();
            var definition = _typeDialogMode == "copy"
                ? SelectedType!.Snapshot() with { ConfigId = id, Name = name, Title = name, Revision = 0, ActionIds = [] }
                : new PlotTypeDefinition { ConfigId = id, Name = name, Title = name };
            var editor = new PlotTypeEditorViewModel(definition, true); AddEditor(editor); Search = ""; OnlyDirty = false; SelectedType = editor;
        }
        IsTypeDialogOpen = false; RefreshCommands();
    }
    /// <summary>
    /// 关闭对话框集合。
    /// </summary>
    [RelayCommand] private void CloseDialogs() { CancelTypeDeletion(); IsTypeDialogOpen = false; IsDeleteAxisOpen = false; IsDiscardOpen = false; IsHelpOpen = false; IsColorOpen = false; IsActionPickerOpen = false; }
    /// <summary>
    /// 关闭浮层。
    /// </summary>
    [RelayCommand] private void CloseOverlays()
    {
        if (_pendingTypeDeletion is not null || IsActionPickerOpen || IsTypeDialogOpen || IsDeleteAxisOpen || IsDiscardOpen || IsHelpOpen || IsColorOpen) { CloseDialogs(); return; }
        IsInspectorOpen = false;
    }
    /// <summary>
    /// 关闭属性检查面板。
    /// </summary>
    [RelayCommand] private void CloseInspector() { IsInspectorOpen = false; IsColorOpen = false; }
    /// <summary>
    /// 打开属性检查面板。
    /// </summary>
    /// <param name="tab">页签。</param>
    [RelayCommand(CanExecute = nameof(HasType))] private void OpenInspector(string? tab)
    {
        if (tab == "chart") InspectorTab = ShowOverlapPreview ? OverlapInspectorTab : 2;
        else if (int.TryParse(tab, out var index)) InspectorTab = index;
        IsInspectorOpen = true;
        if (InspectorTab == 3) RefreshActionChoices();
    }
    /// <summary>
    /// 发起放弃当前草稿的操作。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDiscard))] private void Discard() { IsDiscardOpen = true; }
    /// <summary>
    /// 放弃当前曲线草稿并恢复保存状态。
    /// </summary>
    [RelayCommand]
    private void ConfirmDiscard()
    {
        if (SelectedType is not { } type) return; var saved = Store.Find(type.ConfigId);
        if (saved is null) { type.EditedEvent -= OnEdited; Types.Remove(type); SelectedType = Types.FirstOrDefault(); }
        else { type.Restore(saved); type.AcceptSaved(saved); SelectedAxis = type.Axes.FirstOrDefault(); SelectedSeries = type.Series.FirstOrDefault(); InspectorTab = 0; UpdatePreview(); }
        RefreshActionChoices(); RaisePropertyChanged(nameof(ActionSummary));
        IsDiscardOpen = false; TypeView.Refresh(); RefreshCommands();
    }
    /// <summary>
    /// 添加坐标轴。
    /// </summary>
    /// <param name="direction">坐标轴方向。</param>
    [RelayCommand(CanExecute = nameof(HasType))]
    private void AddAxis(string direction)
    {
        var type = SelectedType!; if (type.Axes.Count >= 100) { ErrorMessage = Language.LangService.Instance.GetValue("UiMaximumOf100Axes"); return; }
        var isX = direction == "X"; var prefix = isX ? "x" : "y"; var n = 1; while (type.Axes.Any(a => a.Id == prefix + n)) n++;
        var axis = new PlotAxisEditorViewModel(new() { Id = prefix + n, Direction = isX ? PlotAxisDirection.X : PlotAxisDirection.Y, Position = isX ? PlotAxisPosition.Bottom : (n % 2 == 0 ? PlotAxisPosition.Right : PlotAxisPosition.Left), Title = Language.LangService.Instance.Format("Ui0Axis1", direction, n), Grid = false });
        type.Axes.Add(axis); SelectedAxis = axis; OpenInspector("0");
    }
    /// <summary>
    /// 复制坐标轴。
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasAxis))]
    private void CopyAxis()
    {
        if (SelectedAxis!.Error.Length > 0 || SelectedType!.Axes.Count >= 100) return;
        var source = SelectedAxis.Snapshot();
        var prefix = source.Direction == PlotAxisDirection.X ? "x" : "y";
        var number = 1; while (SelectedType.Axes.Any(a => a.Id == prefix + number)) number++;
        var copy = new PlotAxisEditorViewModel(source with { Id = prefix + number, Title = source.Title[..Math.Min(55, source.Title.Length)] + Language.LangService.Instance.GetValue("UiCopy") });
        SelectedType.Axes.Add(copy); SelectedAxis = copy; OpenInspector("0");
    }
    /// <summary>
    /// 刷新数据来源集合。
    /// </summary>
    [RelayCommand] private void RefreshSources() { RefreshActionChoices(); RaisePropertyChanged(nameof(ActionSummary)); }
    /// <summary>
    /// 选择坐标轴。
    /// </summary>
    /// <param name="axis">坐标轴。</param>
    [RelayCommand] private void SelectAxis(PlotAxisEditorViewModel? axis) { SelectedAxis = axis; OpenInspector("0"); }
    /// <summary>
    /// 选择曲线系列配置集合。
    /// </summary>
    /// <param name="series">曲线系列配置集合。</param>
    [RelayCommand] private void SelectSeries(PlotSeriesEditorViewModel? series) { SelectedSeries = series; OpenInspector("1"); }
    /// <summary>
    /// 删除坐标轴。
    /// </summary>
    /// <param name="axis">坐标轴。</param>
    [RelayCommand(CanExecute = nameof(CanDeleteAxis))]
    private void DeleteAxis(PlotAxisEditorViewModel? axis)
    {
        axis ??= SelectedAxis;
        if (!CanDeleteAxis(axis)) return;
        var type = SelectedType!; var a = axis!;
        if (!type.Series.Any(s => s.XAxisId == a.Id || s.YAxisId == a.Id)) { RemoveAxis(a); return; }
        SelectedAxis = a;
        if (!ReplacementAxes.Any()) { ErrorMessage = Language.LangService.Instance.GetValue("UiThisAxisStillHasBoundSeriesAddAReplacement"); return; }
        ReplacementAxis = ReplacementAxes.First(); RaisePropertyChanged(nameof(ReplacementAxes)); IsDeleteAxisOpen = true;
    }
    /// <summary>
    /// 删除选中轴，并处理引用该轴的 Series。
    /// </summary>
    [RelayCommand]
    private void ConfirmDeleteAxis()
    {
        if (SelectedType is null || SelectedAxis is null || ReplacementAxis is null || !ReplacementAxes.Contains(ReplacementAxis)) return;
        foreach (var s in SelectedType.Series) { if (s.XAxisId == SelectedAxis.Id) s.XAxisId = ReplacementAxis.Id; if (s.YAxisId == SelectedAxis.Id) s.YAxisId = ReplacementAxis.Id; }
        RemoveAxis(SelectedAxis); IsDeleteAxisOpen = false;
    }
    /// <summary>
    /// 移除坐标轴。
    /// </summary>
    /// <param name="axis">坐标轴。</param>
    private void RemoveAxis(PlotAxisEditorViewModel axis)
    {
        SelectedType!.Axes.Remove(axis);
        if (SelectedAxis == axis) SelectedAxis = SelectedType.Axes.FirstOrDefault();
        UpdatePreview();
    }
    /// <summary>
    /// 判断当前曲线类型是否允许添加 Series。
    /// </summary>
    /// <returns>当前曲线类型是否允许添加 Series的判断结果。</returns>
    private bool CanAddSeries() => HasType() && SelectedType!.XAxes.Any() && SelectedType.YAxes.Any();
    /// <summary>
    /// 添加曲线系列配置集合。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddSeries))]
    private void AddSeries()
    {
        var type = SelectedType!; if (type.Series.Count >= 100) return; var n = 1; while (type.Series.Any(s => s.Id == "s" + n)) n++;
        var item = new PlotSeriesEditorViewModel(new() { Id = "s" + n, Name = Language.LangService.Instance.GetValue("UiChart2") + n, SourceKey = "curve" + n, XAxisId = type.XAxes.First().Id, YAxisId = type.YAxes.First().Id, Color = n % 2 == 0 ? "#69C7AD" : "#A6AEF5" }); type.Series.Add(item); SelectedSeries = item; OpenInspector("1");
    }
    /// <summary>
    /// 删除曲线系列配置集合。
    /// </summary>
    /// <param name="series">曲线系列配置集合。</param>
    [RelayCommand(CanExecute = nameof(CanEditSeries))]
    private void DeleteSeries(PlotSeriesEditorViewModel? series)
    {
        series ??= SelectedSeries;
        if (!CanEditSeries(series)) return;
        var wasSelected = SelectedSeries == series;
        SelectedType!.Series.Remove(series!);
        if (wasSelected) SelectedSeries = SelectedType.Series.FirstOrDefault();
    }
    /// <summary>
    /// 复制曲线系列配置集合。
    /// </summary>
    /// <param name="series">曲线系列配置集合。</param>
    [RelayCommand(CanExecute = nameof(CanEditSeries))]
    private void CopySeries(PlotSeriesEditorViewModel? series)
    {
        series ??= SelectedSeries;
        if (!CanEditSeries(series)) return;
        if (series!.Error.Length > 0) { ErrorMessage = Language.LangService.Instance.GetValue("UiCorrectThisSeriesSettingsFirst"); return; }
        var type = SelectedType!; if (type.Series.Count >= 100) return; var n = 1; while (type.Series.Any(s => s.Id == "s" + n)) n++;
        var item = new PlotSeriesEditorViewModel(series.Snapshot() with { Id = "s" + n, Name = series.Name[..Math.Min(55, series.Name.Length)] + Language.LangService.Instance.GetValue("UiCopy") }); type.Series.Add(item); SelectedSeries = item;
    }
    /// <summary>
    /// 打开颜色。
    /// </summary>
    /// <param name="target">选色目标；axis 表示坐标轴，其余值表示曲线。</param>
    [RelayCommand]
    private void OpenColor(string target)
    {
        _overlapColorTarget = null;
        _colorTarget = target;
        ColorDraft = (target == "axis" ? SelectedAxis?.Color : SelectedSeries?.Color) ?? "#A6AEF5";
        IsColorOpen = true;
    }
    /// <summary>
    /// 确认颜色。
    /// </summary>
    [RelayCommand]
    private void ConfirmColor()
    {
        if (!IsColorOpen) return;
        if (PlotConfigurationRules.ValidColor(ColorDraft))
        {
            if (_overlapColorTarget is { } target) ConfirmOverlapPointColor(target.Type, target.PointId);
            else if (_colorTarget == "axis" && SelectedAxis is not null) SelectedAxis.Color = ColorDraft;
            else if (SelectedSeries is not null) SelectedSeries.Color = ColorDraft;
        }
        IsColorOpen = false;
    }
    /// <summary>
    /// 发送图表预览的缩放请求。
    /// </summary>
    /// <param name="action">流程动作。</param>
    [RelayCommand] private void Zoom(string action) => ViewportRequest = new(++_viewportSequence, action == "in" ? .8 : action == "out" ? 1.25 : 0);
    /// <summary>
    /// 打开曲线配置帮助。
    /// </summary>
    [RelayCommand] private void Help() { IsHelpOpen = true; }
    /// <summary>
    /// 导出当前工位的曲线类型配置。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ExportAsync()
    {
        if (!CanEdit) return;
        try { if (await PlotConfigurationExport.ExportAsync(Store.Snapshot())) Message = Language.LangService.Instance.GetValue("UiExportedChartTypesAxesSeriesAndActionLinksFor"); }
        catch (Exception ex) { ErrorMessage = Language.LangService.Instance.GetValue("UiExportFailed") + ex.GetBaseException().Message; }
    }
    /// <summary>
    /// 导入曲线配置并更新当前工位草稿。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ImportAsync()
    {
        if (!CanEdit) return;
        if (Types.Any(t => t.IsDirty)) { ErrorMessage = Language.LangService.Instance.GetValue("UiSaveTheDraftOrDiscardChangesInChartProperties"); return; }
        var store = Store;
        var stationId = Station!.Id;
        try
        {
            var library = await PlotConfigurationExport.ReadImportAsync();
            if (library is null) return;
            if (!ReferenceEquals(Store, store)) { ErrorMessage = Language.LangService.Instance.GetValue("UiTheStationHasChangedImportAgainAtTheTarget"); return; }
            PermissionSession.Current.Demand("Test.Parameters.Curves");
            IsBusy = true;
            await store.ImportAsync(library);
            if (!ReferenceEquals(Store, store))
            {
                if (_stationDrafts.TryGetValue(stationId, out var draft))
                    _stationDrafts[stationId] = draft with { Types = draft.Types.Concat(store.GetAll()
                        .Where(t => draft.Types.All(e => e.ConfigId != t.ConfigId)).Select(t => new PlotTypeEditorViewModel(t))).ToArray() };
                return;
            }
            foreach (var type in Store.GetAll().Where(t => Types.All(e => e.ConfigId != t.ConfigId))) AddEditor(new(type));
            SelectedType ??= Types.FirstOrDefault(); RefreshActionChoices();
            Message = Language.LangService.Instance.GetValue("UiLibraryImportedIntoTheCurrentStation"); ErrorMessage = "";
        }
        catch (Exception ex) { ErrorMessage = Language.LangService.Instance.GetValue("UiImportFailed") + ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }
    /// <summary>
    /// 处理离开页面时的状态保存和清理。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    public override void OnNavigatedFrom(NavigationContext context) { CloseDialogs(); IsInspectorOpen = false; }
}
