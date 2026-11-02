using BarChip.View.Services.Devices;
using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Store;
using BarChip.View.ViewModels.Calibration;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class CalibrationViewModel : BindableBase, IModelDraft
{
    private readonly AppContext _context;
    private readonly Dispatcher _dispatcher;
    private ObservableCollection<StationCondition>? _source;
    private CalibrationStationEditorViewModel? _selected;
    private string _search = "", _messageKey = "";
    private bool _busy, _deviationFirst, _benchOpen = true, _synchronizing, _initialized;
    private CalibrationRange _range;

    /// <summary>
    /// 初始化 CalibrationViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    public CalibrationViewModel(AppContext context) : this(context, new TemperatureCalibrationService()) { }
    /// <summary>
    /// 初始化 CalibrationViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    /// <param name="temperatureDevices">温度校准设备服务。</param>
    public CalibrationViewModel(AppContext context, TemperatureCalibrationService temperatureDevices)
    {
        TemperatureCalibration = new(context, temperatureDevices);
        _context = context; _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        StationsView = new ListCollectionView(Stations) { Filter = Match };
        context.RegisterModelDraft(this);
        WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(context, nameof(context.ActiveModelChanged), ModelChanged);
        WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context, nameof(context.StationConfigurationChanged), StationConfigurationChanged);
        WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
    }
    /// <summary>
    /// 温度校准配置。
    /// </summary>
    public TemperatureCalibrationViewModel TemperatureCalibration { get; }
    /// <summary>
    /// 是否显示温度校准页面。
    /// </summary>
    public bool IsTemperatureCalibration
    {
        get;
        set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsResultCalibration)); }
    }
    /// <summary>
    /// 是否显示结果校准页面。
    /// </summary>
    public bool IsResultCalibration { get => !IsTemperatureCalibration; set { if (value) IsTemperatureCalibration = false; } }
    /// <summary>
    /// 保存当前实例。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task SaveCurrentAsync()
    {
        if (IsTemperatureCalibration) { if (TemperatureCalibration.SaveCommand.CanExecute(null)) await TemperatureCalibration.SaveCommand.ExecuteAsync(null); }
        else if (SaveCommand.CanExecute(null)) await SaveCommand.ExecuteAsync(null);
    }
    /// <summary>
    /// 工位集合。
    /// </summary>
    public ObservableCollection<CalibrationStationEditorViewModel> Stations { get; } = new();
    /// <summary>
    /// 筛选排序后的工位视图。
    /// </summary>
    public ListCollectionView StationsView { get; }
    /// <summary>
    /// 当前选中的工位。
    /// </summary>
    public CalibrationStationEditorViewModel? SelectedStation
    {
        get => _selected;
        set { if (SetProperty(ref _selected, value)) { MessageKey = ""; NotifyState(); } }
    }
    /// <summary>
    /// 搜索文本。
    /// </summary>
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) RefreshFilter(); } }
    /// <summary>
    /// 是否优先按偏差排序。
    /// </summary>
    public bool DeviationFirst { get => _deviationFirst; set { if (SetProperty(ref _deviationFirst, value)) RefreshFilter(); } }
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) NotifyState(); } }
    /// <summary>
    /// 是否允许编辑。
    /// </summary>
    public bool CanEdit => _initialized && !IsBusy && PermissionSession.Current.CanAccess(ApplicationPermissions.Calibration);
    /// <summary>
    /// 是否具有工位集合。
    /// </summary>
    public bool HasStations => Stations.Count > 0;
    /// <summary>
    /// 波长校准表格的列数。
    /// </summary>
    public int WavelengthColumnCount => Stations.Select(s => s.Wavelengths.Count).DefaultIfEmpty(0).Max();
    /// <summary>
    /// 是否存在符合筛选条件的工位。
    /// </summary>
    public bool HasVisibleStations => !StationsView.IsEmpty;
    /// <summary>
    /// 是否具有当前选择。
    /// </summary>
    public bool HasSelection => SelectedStation is not null;
    /// <summary>
    /// 校准工作区是否展开。
    /// </summary>
    public bool IsWorkbenchOpen { get => _benchOpen; set { if (SetProperty(ref _benchOpen, value)) RaisePropertyChanged(nameof(ShowWorkbench)); } }
    /// <summary>
    /// 是否显示校准工作区。
    /// </summary>
    public bool ShowWorkbench => IsWorkbenchOpen && HasSelection;
    /// <summary>
    /// 档位或数值范围。
    /// </summary>
    public CalibrationRange Range
    {
        get => _range;
        private set
        {
            if (!SetProperty(ref _range, value)) return;
            foreach (var name in new[] { nameof(IsKeyRange), nameof(IsCompensationRange), nameof(IsAllRange) }) RaisePropertyChanged(name);
        }
    }
    /// <summary>
    /// 是否为关键区间。
    /// </summary>
    public bool IsKeyRange => Range == CalibrationRange.Key;
    /// <summary>
    /// 是否采用补偿区间。
    /// </summary>
    public bool IsCompensationRange => Range == CalibrationRange.Compensation;
    /// <summary>
    /// 是否选择全部统计范围。
    /// </summary>
    public bool IsAllRange => Range == CalibrationRange.All;
    /// <summary>
    /// 提示或日志消息键。
    /// </summary>
    public string MessageKey { get => _messageKey; private set { if (SetProperty(ref _messageKey, value)) RaisePropertyChanged(nameof(HasMessage)); } }
    /// <summary>
    /// 是否具有提示或日志消息。
    /// </summary>
    public bool HasMessage => MessageKey.Length > 0;
    /// <summary>
    /// 是否为错误提示。
    /// </summary>
    public bool IsError { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 错误详细信息。
    /// </summary>
    public string ErrorDetail { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否存在未保存修改。
    /// </summary>
    public bool HasUnsavedChanges => Stations.Any(s => s.IsDirty);
    /// <summary>
    /// 是否允许保存。
    /// </summary>
    private bool CanSave => CanEdit && SelectedStation?.IsDirty == true;
    /// <summary>
    /// 是否允许生成校准系数。
    /// </summary>
    private bool CanGenerate => CanEdit && SelectedStation is not null;

    /// <summary>
    /// 异步加载配置并初始化当前对象。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await _context.InitParam; AttachSource(); await TemperatureCalibration.InitializeAsync(); _initialized = true; MessageKey = ""; }
        catch (Exception ex) { ShowMessage("CalLoadError", true, ex.Message); }
        finally { IsBusy = false; }
    }
    /// <summary>
    /// 重新尝试加载当前页面的数据。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task RetryAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await _context.RetryInitializationAsync(); AttachSource(); await TemperatureCalibration.InitializeAsync(); _initialized = true; MessageKey = ""; }
        catch (Exception ex) { ShowMessage("CalLoadError", true, ex.Message); }
        finally { IsBusy = false; }
    }
    /// <summary>
    /// 订阅数据来源。
    /// </summary>
    private void AttachSource()
    {
        var source = _context.Condition?.StationConditions;
        if (!ReferenceEquals(source, _source))
        {
            if (_source is not null) CollectionChangedEventManager.RemoveHandler(_source, StationsChanged);
            foreach (var item in Stations) item.Dispose();
            Stations.Clear(); SelectedStation = null; _source = source;
            if (_source is not null) CollectionChangedEventManager.AddHandler(_source, StationsChanged);
        }
        SynchronizeStations();
    }
    /// <summary>
    /// 在工位集合变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="args">事件参数。</param>
    private void StationsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.InvokeAsync(SynchronizeStations); return; }
        SynchronizeStations();
    }
    /// <summary>
    /// 同步工位集合。
    /// </summary>
    private void SynchronizeStations()
    {
        var selectedId = SelectedStation?.Id; _synchronizing = true;
        try
        {
            var desired = _source?.ToArray() ?? Array.Empty<StationCondition>();
            foreach (var stale in Stations.Where(row => !desired.Contains(row.Station)).ToArray()) { stale.Dispose(); Stations.Remove(stale); }
            for (var i = 0; i < desired.Length; i++)
            {
                var item = Stations.FirstOrDefault(row => ReferenceEquals(row.Station, desired[i]));
                if (item is null) Stations.Insert(i, new(desired[i], EditorChanged));
                else { if (Stations.IndexOf(item) != i) Stations.Move(Stations.IndexOf(item), i); item.RefreshSpectralPoints(); }
            }
            SelectedStation = Stations.FirstOrDefault(s => s.Id == selectedId) ?? Stations.FirstOrDefault();
        }
        finally { _synchronizing = false; }
        RefreshFilter(); NotifyState();
    }
    /// <summary>
    /// 在型号或编辑模型变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ModelChanged(object? sender, ActiveModelChangedEventArgs e) => AttachSource();
    /// <summary>
    /// 在工位配置变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void StationConfigurationChanged(object? sender, StationConfigurationChangedEventArgs e)
        => Stations.FirstOrDefault(s => s.Id == e.StationId)?.RefreshSpectralPoints();
    /// <summary>
    /// 判断条目是否符合当前搜索和筛选条件。
    /// </summary>
    /// <param name="item">当前条目。</param>
    /// <returns>条目是否符合当前搜索和筛选条件。</returns>
    private bool Match(object item) => item is CalibrationStationEditorViewModel row && (string.IsNullOrWhiteSpace(Search) ||
        row.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) || row.Prefix.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase));
    /// <summary>
    /// 刷新筛选条件。
    /// </summary>
    private void RefreshFilter()
    {
        if (_synchronizing) return;
        var selected = SelectedStation;
        using (StationsView.DeferRefresh()) { StationsView.CustomSort = DeviationFirst ? new DeviationComparer() : null; }
        StationsView.Refresh();
        if (selected is not null && Stations.Contains(selected)) SelectedStation = selected;
        RaisePropertyChanged(nameof(HasVisibleStations));
    }
    private sealed class DeviationComparer : IComparer
    {
        /// <summary>
        /// 比较两个对象的排序值。
        /// </summary>
        /// <param name="x">横坐标。</param>
        /// <param name="y">纵坐标。</param>
        /// <returns>小于零、等于零或大于零，分别表示排在前面、相同或后面。</returns>
        public int Compare(object? x, object? y)
        {
            var a = (CalibrationStationEditorViewModel)x!; var b = (CalibrationStationEditorViewModel)y!;
            var comparison = (b.MaximumDeviation is { } bv ? Math.Abs(bv) : -1).CompareTo(a.MaximumDeviation is { } av ? Math.Abs(av) : -1);
            return comparison != 0 ? comparison : (a.Station.Info?.Index ?? 0).CompareTo(b.Station.Info?.Index ?? 0);
        }
    }
    /// <summary>
    /// 在编辑器变化后更新关联状态。
    /// </summary>
    private void EditorChanged()
    {
        if (_synchronizing) return;
        MessageKey = ""; NotifyState();
    }
    /// <summary>
    /// 通知更新运行状态。
    /// </summary>
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(CanEdit), nameof(HasSelection), nameof(HasStations), nameof(ShowWorkbench), nameof(HasUnsavedChanges), nameof(WavelengthColumnCount) }) RaisePropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged(); GenerateCommand.NotifyCanExecuteChanged();
    }
    /// <summary>
    /// 在权限变化后刷新可见内容和命令状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void AccessChanged(object? sender, EventArgs e) => NotifyState();
    /// <summary>
    /// 向用户显示当前操作结果。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="error">错误信息。</param>
    /// <param name="detail">详细信息。</param>
    private void ShowMessage(string key, bool error = false, string detail = "") { IsError = error; ErrorDetail = detail; MessageKey = key; }
    /// <summary>
    /// 更新当前选择的档位或显示范围。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    [RelayCommand]
    private void SetRange(string range)
    {
        if (!Enum.TryParse<CalibrationRange>(range, out var value)) return;
        Range = value; if (value == CalibrationRange.All) IsWorkbenchOpen = false;
    }
    /// <summary>
    /// 切换校准工作区的展开状态。
    /// </summary>
    [RelayCommand]
    private void ToggleWorkbench()
    {
        IsWorkbenchOpen = !IsWorkbenchOpen;
        if (IsWorkbenchOpen && IsAllRange) Range = CalibrationRange.Key;
    }
    /// <summary>
    /// 打开工位。
    /// </summary>
    [RelayCommand]
    private void OpenStation() => IsWorkbenchOpen = true;
    /// <summary>
    /// 清除搜索文本。
    /// </summary>
    [RelayCommand]
    private void ClearSearch() => Search = "";
    /// <summary>
    /// 根据实测值和标准值计算校准系数。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private void Generate()
    {
        if (!CanGenerate) return;
        var error = SelectedStation!.Generate();
        if (error is not null) { ShowMessage(error, true); return; }
        MessageKey = "";
    }
    /// <summary>
    /// 异步保存当前编辑内容。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        try { await SaveEditorsAsync(new[] { SelectedStation! }); }
        catch (Exception) { /* The draft and localized error are retained by SaveEditorsAsync. */ }
    }
    /// <summary>
    /// 保存当前作用域内尚未提交的编辑草稿。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task SavePendingAsync() => SaveEditorsAsync(Stations.Where(s => s.IsDirty).ToArray());
    /// <summary>
    /// 保存编辑器集合。
    /// </summary>
    /// <param name="editors">编辑器集合。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task SaveEditorsAsync(IReadOnlyList<CalibrationStationEditorViewModel> editors)
    {
        if (editors.Count == 0) return;
        PermissionSession.Current.Demand(ApplicationPermissions.Calibration);
        if (IsBusy) throw new InvalidOperationException("Calibration save is already in progress.");
        foreach (var editor in editors)
        {
            if (editor.Validate() is not { } error) continue;
            SelectedStation = editor; IsWorkbenchOpen = true; ShowMessage(error, true);
            throw new InvalidOperationException(error);
        }
        IsBusy = true;
        var original = editors.ToDictionary(e => e, e => e.Station.Calibration);
        try
        {
            foreach (var editor in editors)
            {
                var snapshot = editor.Snapshot(); snapshot.SavedAt = DateTimeOffset.UtcNow; editor.Station.Calibration = snapshot;
            }
            if (!await _context.SaveAsync()) throw new IOException("Calibration parameters could not be saved.");
            foreach (var editor in editors) { editor.Accept(editor.Station.Calibration); _context.NotifyStationConfigurationChanged(editor.Id); }
            RefreshFilter(); MessageKey = "";
        }
        catch (Exception ex)
        {
            foreach (var item in original) item.Key.Station.Calibration = item.Value;
            ShowMessage("CalSaveError", true, ex.Message); throw;
        }
        finally { IsBusy = false; }
    }
    /// <summary>
    /// 在型号切换后重新加载该型号的配置。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task ReloadForModelAsync()
    {
        if (_dispatcher.CheckAccess()) { AttachSource(); MessageKey = ""; return Task.CompletedTask; }
        return _dispatcher.InvokeAsync(() => { AttachSource(); MessageKey = ""; }).Task;
    }
}
