using BarChip.Common.Models;
using BarChip.Flow.Metadata;
using BarChip.View.Services.Plots;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.ViewModels.Plots;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class CurvilinearViewModel
{
    private readonly AppContext _context;
    private Guid? _stationId;
    private readonly Dictionary<Guid, StationDraft> _stationDrafts = new();
    /// <summary>
    /// 工位曲线类型和当前选择的编辑草稿。
    /// </summary>
    /// <param name="Types">类型集合。</param>
    /// <param name="Selected">当前选中项。</param>
    /// <param name="Axis">坐标轴。</param>
    /// <param name="Series">曲线系列配置集合。</param>
    /// <param name="Search">搜索文本。</param>
    /// <param name="OnlyDirty">是否仅显示有修改的条目。</param>
    private sealed record StationDraft(PlotTypeEditorViewModel[] Types, PlotTypeEditorViewModel? Selected,
        PlotAxisEditorViewModel? Axis, PlotSeriesEditorViewModel? Series, string Search, bool OnlyDirty);
    /// <summary>
    /// 切换型号前缓存的工位曲线草稿集合。
    /// </summary>
    /// <param name="Drafts">未保存的编辑草稿集合。</param>
    /// <param name="StationId">工位的稳定标识。</param>
    private sealed record DraftCheckpoint(Dictionary<Guid, StationDraft> Drafts, Guid? StationId);
    /// <summary>
    /// 持久化存储。
    /// </summary>
    public PlotTypeConfigurationService Store { get; private set; } = null!;
    /// <summary>
    /// 是否存在未保存修改。
    /// </summary>
    public bool HasUnsavedChanges => Types.Any(t => t.IsDirty) || _stationDrafts
        .Where(pair => _context.Condition?.StationConditions.Any(s => s.Id == pair.Key) == true)
        .Any(pair => pair.Value.Types.Any(t => t.IsDirty));

    /// <summary>
    /// 缓存当前工位尚未保存的曲线草稿。
    /// </summary>
    private void CacheDraft()
    {
        if (_stationId is { } id && _context.Condition?.StationConditions.Any(s => s.Id == id) == true)
            _stationDrafts[id] = new(Types.ToArray(), SelectedType, SelectedAxis, SelectedSeries, Search, OnlyDirty);
        foreach (var idToRemove in _stationDrafts.Keys.Where(id => _context.Condition?.StationConditions.Any(s => s.Id == id) != true).ToArray())
            _stationDrafts.Remove(idToRemove);
    }

    /// <summary>
    /// 在工位切换后加载该工位的配置。
    /// </summary>
    /// <param name="station">工位。</param>
    protected override void OnStationChanged(StationCondition? station)
    {
        if (station?.Id == _stationId && _initialized) return;
        _overlapPointObserver?.Dispose();
        _overlapPointObserver = station is null ? null : new(station, UpdatePreview);
        CacheDraft();
        foreach (var type in Types) type.EditedEvent -= OnEdited;
        Types.Clear();
        _stationId = station?.Id;
        _initialized = station is not null;
        Store = station is null ? null! : _context.GetPlotTypes(station.Id);
        RaisePropertyChanged(nameof(Store));
        CloseDialogs(); IsInspectorOpen = false; ErrorMessage = "";
        if (station is not null)
        {
            Store.ActionCatalog = _actionCatalog;
            _stationDrafts.TryGetValue(station.Id, out var draft);
            foreach (var type in draft?.Types ?? Store.GetAll().Select(t => new PlotTypeEditorViewModel(t)).ToArray()) AddEditor(type);
            Search = draft?.Search ?? ""; OnlyDirty = draft?.OnlyDirty ?? false;
            SelectedType = draft?.Selected ?? Types.FirstOrDefault();
            SelectedAxis = draft?.Axis ?? SelectedType?.Axes.FirstOrDefault();
            SelectedSeries = draft?.Series ?? SelectedType?.Series.FirstOrDefault();
        }
        else { SelectedType = null; Search = ""; OnlyDirty = false; }
        UpdatePreview();
        if (station is null) Message = Language.LangService.Instance.GetValue("UiSelectAStationToConfigureChartAxes");
        TypeView.Refresh(); RaisePropertyChanged(nameof(CanEdit)); RefreshCommands();
    }

    /// <summary>
    /// 保存当前作用域内尚未提交的编辑草稿。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SavePendingAsync()
    {
        await _typeChangesGate.WaitAsync();
        try
        {
            CacheDraft();
            if (HasUnsavedChanges) PermissionSession.Current.Demand("Test.Parameters.Curves");
            var pending = _stationDrafts.SelectMany(pair => pair.Value.Types.Where(t => t.IsDirty)
                .Select(type => (Store: _context.GetPlotTypes(pair.Key), Type: type))).ToArray();
            foreach (var item in pending)
                if (item.Type.Error.Length > 0) throw new InvalidOperationException(Language.LangService.Instance.Format("UiInvalidConfigurationForChartType01", item.Type.Name, item.Type.Error));
            foreach (var item in pending) item.Type.AcceptSaved(await item.Store.SaveAsync(item.Type.Snapshot()));
            TypeView.Refresh(); RefreshCommands();
        }
        finally { _typeChangesGate.Release(); }
    }

    /// <summary>
    /// 在型号切换后重新加载该型号的配置。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task ReloadForModelAsync()
    {
        if (Station is { } station) ClearStation(station.Id);
        _stationDrafts.Clear();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 捕获当前页面尚未保存的编辑状态。
    /// </summary>
    /// <returns>可用于恢复当前编辑状态的草稿快照。</returns>
    public object CaptureDraft()
    {
        CacheDraft();
        return new DraftCheckpoint(new(_stationDrafts), _stationId);
    }

    /// <summary>
    /// 恢复此前捕获的编辑状态。
    /// </summary>
    /// <param name="checkpoint">此前捕获的草稿快照。</param>
    public void RestoreDraft(object checkpoint)
    {
        var state = (DraftCheckpoint)checkpoint;
        _stationDrafts.Clear();
        foreach (var pair in state.Drafts) _stationDrafts.Add(pair.Key, pair.Value);
        if (state.StationId is { } id)
        {
            var navigation = new Prism.Regions.NavigationContext(null!, new Uri("CurvilinearView", UriKind.Relative));
            foreach (var pair in Constant.StationNavigation.For(id, fromConfiguration: true))
                navigation.Parameters.Add(pair.Key, pair.Value);
            OnNavigatedTo(navigation);
        }
    }
}
