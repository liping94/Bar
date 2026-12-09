using BarChip.Common.Models;
using BarChip.Flow.Operation;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.View.Services.Diagnostics;
using BarChip.View.Services.Operation;
using System.ComponentModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows.Threading;
using BarChip.View.Store;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using HandyControl.Tools.Extension;
using Dialog = HandyControl.Controls.Dialog;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
    private DateTime? _todayDate;
    private DateTime? _lastRetentionPurgeDate;
    private DispatcherTimer? _todayTimer;
    private bool _todayRefreshRunning;
    private bool _todayRefreshPending;
    private int _rangeStatisticsRequest;
    private bool _retentionLoaded;
    private bool _savingRetention;

    /// <summary>
    /// 当前测试型号名称。
    /// </summary>
    public string ActiveModelName => _context.ActiveModel?.Name ?? "—";
    /// <summary>
    /// 是否允许打开型号管理。
    /// </summary>
    public bool CanOpenModels => CanEdit && _context.Models is not null;
    /// <summary>
    /// 当日生产统计。
    /// </summary>
    public ProductionSummary TodaySummary { get; private set => SetProperty(ref field, value); } = ProductionSummary.Empty;
    /// <summary>
    /// 指定日期范围的生产统计。
    /// </summary>
    public ProductionSummary RangeSummary { get; private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(RangeHasYieldData)); } } = ProductionSummary.Empty;
    /// <summary>
    /// 当前统计范围是否具有良率数据。
    /// </summary>
    public bool RangeHasYieldData => RangeSummary.OkChips + RangeSummary.NgChips > 0;
    /// <summary>范围查询是否选择模拟记录。默认查询正式记录。</summary>
    public bool ShowSimulationStatistics
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            RangeSummary = ProductionSummary.Empty;
            if (IsYieldOpen) _ = QueryRangeSummaryAsync();
        }
    }
    /// <summary>
    /// 统计范围的开始时间。
    /// </summary>
    public DateTime RangeStart { get; set => SetProperty(ref field, value); } = DateTime.Today;
    /// <summary>
    /// 统计范围的结束时间。
    /// </summary>
    public DateTime RangeEnd { get; set => SetProperty(ref field, value); } = DateTime.Today.AddDays(1).AddSeconds(-1);
    /// <summary>
    /// 良率统计筛选使用的 Bar 编号关键字（不区分大小写包含匹配）。
    /// </summary>
    public string BarNoFilter { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 统计数据错误信息。
    /// </summary>
    public string StatisticsError { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>是否展开良率统计弹窗内的数据保留天数设置栏。</summary>
    public bool IsYieldRetentionOpen
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && value) _ = LoadRetentionDaysAsync();
        }
    }

    /// <summary>当前用户是否具有修改数据存储与保留天数设置的权限。</summary>
    public bool CanEditRetention => PermissionSession.Current.CanAccess(ApplicationPermissions.DataStorage);

    /// <summary>已保存的生产数据保留天数（0 表示永久保留）。</summary>
    public int SavedRetentionDays
    {
        get;
        private set
        {
            if (SetProperty(ref field, value)) SaveRetentionDaysCommand.NotifyCanExecuteChanged();
        }
    } = DataStorageSettings.DefaultProductionRetentionDays;

    /// <summary>生产数据保留天数输入文本。</summary>
    public string RetentionDaysInput
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            RaisePropertyChanged(nameof(RetentionDaysError));
            SaveRetentionDaysCommand.NotifyCanExecuteChanged();
        }
    } = DataStorageSettings.DefaultProductionRetentionDays.ToString(CultureInfo.InvariantCulture);

    /// <summary>生产数据保留天数输入校验提示，紧贴输入框展示。</summary>
    [Language.LocalizedProperty]
    public string RetentionDaysError => TryParseRetentionDays(RetentionDaysInput, out _)
        ? ""
        : LangService.Instance.GetValue("DataStorageRetentionDaysInvalid");

    /// <summary>
    /// 打开测试型号选择和管理窗口。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOpenModels))]
    private async Task OpenModelDialogAsync()
    {
        if (!CanOpenModels) return;
        var switched = await Dialog.Show<TestModelDialogView>(token: "HomePage")
            .Initialize<TestModelDialogViewModel>(vm => vm.Initialize(SwitchModelFromDialogAsync))
            .GetResultAsync<bool?>();
        // 对话框返回成功时才提示，取消、重复选择和切换失败都不会显示成功消息。
        if (switched == true && _context.ActiveModel is { } activeModel)
           _notifications.Success(Language.LangService.Instance.Format("UiSwitchedTo0", activeModel.Name), waitTime: 2);
    }

    /// <summary>
    /// 根据型号对话框结果切换测试型号。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="saveChanges">是否先保存当前修改。</param>
    /// <returns>根据型号对话框结果切换测试型号是否成功。</returns>
    private async Task<bool> SwitchModelFromDialogAsync(Guid id, bool saveChanges)
    {
        if (!CanOpenModels) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiModelsCannotBeSwitchedDuringTesting"));
        if (_context.ActiveModel?.Id == id) return false;
        _switchingModel = true;
        NotifyState();
        try
        {
            if (saveChanges) await _context.SaveUnsavedModelChangesAsync();
            await _context.SwitchModelAsync(id);
            Message = "";
            return true;
        }
        finally { _switchingModel = false; NotifyState(); }
    }

    /// <summary>
    /// 在当前测试型号变化后更新关联状态。
    /// </summary>
    /// <param name="args">事件参数。</param>
    private void OnActiveModelChanged(ActiveModelChangedEventArgs args)
    {
        _runCoordinator.DisposeSignalSession();
        _roundCurves.ClearAll();
        RaisePropertyChanged(nameof(ActiveModelName));
        if (!_initialized) return;
        if (Settings is not null) PropertyChangedEventManager.RemoveHandler(Settings, OnSettingsChanged, "");
        if (_source is not null) CollectionChangedEventManager.RemoveHandler(_source, StationsChanged);
        _source = null;
        foreach (var source in _spectralSources.Values) CollectionChangedEventManager.RemoveHandler(source, SpectralChanged);
        _spectralSources.Clear();
        CloseChart();
        SelectedStation = null;
        DetailTab = 0;
        foreach (var station in Stations) station.Temperature.Dispose();
      Stations.Clear(); Charts.Clear(); ChartRows.Clear(); StationChartRows.Clear(); FocusedChartStation = null;
        Settings = _context.Condition!.OperationCondition;
        PropertyChangedEventManager.AddHandler(Settings, OnSettingsChanged, "");
        var type = Settings.MagazineTypes.Single(t => t.Id == Settings.SelectedMagazineTypeId);
        PublishMagazine(type, PrepareMagazine(type, _context.SavedChipsPerBar, Settings.Mode, $"{_boxSequence + 1:000}"));
        SynchronizeStations();
        RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
        if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
        RefreshResults();
        NotifyState();
    }

    private void StartTodaySummaryUpdates()
    {
        if (_todayTimer is null)
        {
            _todayTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMinutes(1) };
            _todayTimer.Tick += (_, _) => { if (_todayDate != DateTime.Today) RequestTodaySummary(); };
            _todayTimer.Start();
        }
        RequestTodaySummary();
    }

    private void RequestTodaySummary()
    {
        // 多工位同时结束时只保留一次待刷新请求，避免并发查询和旧结果回写。
        _todayRefreshPending = true;
        if (_todayRefreshRunning) return;
        _todayRefreshRunning = true;
        _ = RefreshTodaySummaryAsync();
    }

    private async Task RefreshTodaySummaryAsync()
    {
        try
        {
            while (_todayRefreshPending)
            {
                _todayRefreshPending = false;
                var day = DateTime.Today;
                if (_todayDate is { } previous && previous != day)
                {
                    _todayDate = null;
                    PublishTodaySummary(ProductionSummary.Empty);
                }

                try
                {
                    var start = new DateTimeOffset(day).ToUniversalTime();
                    var end = new DateTimeOffset(day.AddDays(1)).ToUniversalTime();
                    var summary = await _resultStore.QueryStatisticsAsync(start, end);
                    if (DateTime.Today != day)
                    {
                        _todayRefreshPending = true;
                        continue;
                    }
                    _todayDate = day;
                    PublishTodaySummary(ProductionSummary.FromTotals(summary));
                    OperationStartupMetrics.Mark("today-summary-ready");
                    if (_lastRetentionPurgeDate != day)
                    {
                        _lastRetentionPurgeDate = day;
                        _ = PurgeExpiredOnScheduleAsync();
                    }
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning(ex, "加载当日生产统计失败");
                }
            }
        }
        finally { _todayRefreshRunning = false; }
    }

    private void PublishTodaySummary(ProductionSummary summary)
    {
        if (TodaySummary == summary) return;
        TodaySummary = summary;
        foreach (var name in new[] { nameof(CompletedBars), nameof(CompletedChips), nameof(OkChips), nameof(NgChips),
            nameof(Yield), nameof(HasYieldData) }) RaisePropertyChanged(name);
    }

    /// <summary>
    /// 按快捷天数设置良率统计日期范围并触发查询。
    /// </summary>
    [RelayCommand]
    private void SelectYieldDatePreset(string? daysText)
    {
        if (!int.TryParse(daysText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) || days < 1)
            return;
        var today = DateTime.Today;
        RangeStart = today.AddDays(-(days - 1));
        RangeEnd = today.AddDays(1).AddSeconds(-1);
        _ = QueryRangeSummaryAsync();
    }

    /// <summary>
    /// 清空 BarNo 筛选并重新查询。
    /// </summary>
    [RelayCommand]
    private void ClearBarNoFilter()
    {
        if (string.IsNullOrEmpty(BarNoFilter)) return;
        BarNoFilter = "";
        _ = QueryRangeSummaryAsync();
    }

    private bool CanSaveRetentionDays()
        => CanEditRetention && !_savingRetention
           && TryParseRetentionDays(RetentionDaysInput, out var days)
           && days != SavedRetentionDays;

    /// <summary>
    /// 保存生产数据保留天数，并在缩短保留期时提示是否立即清理过期记录。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveRetentionDays))]
    private async Task SaveRetentionDaysAsync()
    {
        if (!CanSaveRetentionDays() || !TryParseRetentionDays(RetentionDaysInput, out var days)) return;
        _savingRetention = true;
        SaveRetentionDaysCommand.NotifyCanExecuteChanged();
        try
        {
            var previousDays = SavedRetentionDays;
            var current = await _context.DataStorage.ReadAsync();
            var saved = await _context.DataStorage.SaveAsync(current with { ProductionRetentionDays = days });
            ApplySavedRetentionDays(saved.ProductionRetentionDays);
            _notifications.Success(LangService.Instance.GetValue("UiSavedSuccessfully"));

            var shortened = saved.ProductionRetentionDays > 0
                && (previousDays == 0 || saved.ProductionRetentionDays < previousDays);
            if (shortened)
            {
                var confirm = LangService.Instance.Format("DataStorageRetentionConfirmPurge", saved.ProductionRetentionDays);
                if (await _notifications.ConfirmAsync(confirm))
                {
                    var purge = await _resultStore.PurgeExpiredAsync(saved.ProductionRetentionDays);
                    Serilog.Log.Information("已按保留策略({RetentionDays} 天)清理过期生产记录：{DeletedRuns} 轮，{DeletedResults} 条工位结果",
                        saved.ProductionRetentionDays, purge.DeletedRuns, purge.DeletedResults);
                    _notifications.Success(LangService.Instance.Format("DataStoragePurgeCompleted", purge.DeletedRuns, purge.DeletedResults));
                    RequestTodaySummary();
                    if (IsYieldOpen) _ = QueryRangeSummaryAsync();
                }
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "保存生产数据保留天数失败");
            _notifications.Error(ex.GetBaseException().Message);
        }
        finally
        {
            _savingRetention = false;
            SaveRetentionDaysCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task LoadRetentionDaysAsync()
    {
        try
        {
            var settings = await _context.DataStorage.ReadAsync();
            ApplySavedRetentionDays(settings.ProductionRetentionDays);
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "读取生产数据保留天数失败");
        }
    }

    private async Task PurgeExpiredOnScheduleAsync()
    {
        try
        {
            var settings = await _context.DataStorage.ReadAsync();
            if (!_retentionLoaded)
                _ = _dispatcher.BeginInvoke(new Action(() => ApplySavedRetentionDays(settings.ProductionRetentionDays)));
            var purge = await _resultStore.PurgeExpiredAsync(settings.ProductionRetentionDays);
            if (purge.DeletedRuns > 0)
            {
                Serilog.Log.Information("已按保留策略({RetentionDays} 天)自动清理过期生产记录：{DeletedRuns} 轮，{DeletedResults} 条工位结果",
                    settings.ProductionRetentionDays, purge.DeletedRuns, purge.DeletedResults);
                _ = _dispatcher.BeginInvoke(new Action(() =>
                {
                    RequestTodaySummary();
                    if (IsYieldOpen) _ = QueryRangeSummaryAsync();
                }));
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "自动清理过期生产记录失败");
        }
    }

    private void ApplySavedRetentionDays(int days)
    {
        _retentionLoaded = true;
        SavedRetentionDays = days;
        RetentionDaysInput = days.ToString(CultureInfo.InvariantCulture);
    }

    private void OnDataStorageSettingsSaved(object? sender, DataStorageSettingsChangedEventArgs args)
    {
        void Sync() => ApplySavedRetentionDays(args.Settings.ProductionRetentionDays);
        if (_dispatcher.CheckAccess()) Sync();
        else if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke(new Action(Sync));
    }

    private static bool TryParseRetentionDays(string? text, out int days)
        => int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out days)
           && DataStorageSettingsStore.IsValidRetentionDays(days);

    /// <summary>
    /// 查询指定时间、BarNo 和记录类别的统计。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand]
    private async Task QueryRangeSummaryAsync()
    {
        var request = ++_rangeStatisticsRequest;
        if (RangeEnd < RangeStart) { StatisticsError = Language.LangService.Instance.GetValue("UiEndTimeCannotBeEarlierThanStartTime"); return; }
        StatisticsError = "";
        try
        {
            var start = new DateTimeOffset(DateTime.SpecifyKind(RangeStart, DateTimeKind.Local)).ToUniversalTime();
            var end = new DateTimeOffset(DateTime.SpecifyKind(RangeEnd, DateTimeKind.Local)).AddSeconds(1).ToUniversalTime();
            var filter = new ProductionStatisticsFilter(start, end, ShowSimulationStatistics, BarNoFilter);
            var summary = await _resultStore.QueryStatisticsAsync(filter);
            // 连续切换类别或重新查询时，只应用最后一次请求的结果。
            if (request == _rangeStatisticsRequest)
                RangeSummary = ProductionSummary.FromTotals(summary);
        }
        catch (Exception ex)
        {
            if (request == _rangeStatisticsRequest)
                StatisticsError = Language.LangService.Instance.GetValue("UiStatisticsQueryFailed") + ex.GetBaseException().Message;
        }
    }

    /// <summary>
    /// 在本次会话的测试结果变化后更新关联状态。
    /// </summary>
    private void OnSessionResultsChanged()
    {
        RequestTodaySummary();
        if (IsYieldOpen) _ = QueryRangeSummaryAsync();
    }

}
