using BarChip.View.Services.Diagnostics;
using BarChip.View.Services.Operation;
using System.ComponentModel;
using System.Collections.Specialized;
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
    private DispatcherTimer? _todayTimer;
    private bool _todayRefreshRunning;
    private bool _todayRefreshPending;
    private int _rangeStatisticsRequest;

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
    public ProductionSummary TodaySummary { get; private set => SetProperty(ref field, value); } = new(0, 0, 0, 0, 0);
    /// <summary>
    /// 指定日期范围的生产统计。
    /// </summary>
    public ProductionSummary RangeSummary { get; private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(RangeHasYieldData)); } } = new(0, 0, 0, 0, 0);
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
            RangeSummary = new(0, 0, 0, 0, 0);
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
    /// 统计数据错误信息。
    /// </summary>
    public string StatisticsError { get; private set => SetProperty(ref field, value); } = "";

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
           Growl.Success(new GrowlInfo
           {
               Message = Language.LangService.Instance.Format("UiSwitchedTo0", activeModel.Name),
               WaitTime = 2,
               ShowDateTime = false,
               Token = "HomePage"
           });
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
        DisposeSignalSession();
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
                    PublishTodaySummary(new(0, 0, 0, 0, 0));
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
                    PublishTodaySummary(new(summary.CompletedBars, summary.TotalChips, summary.OkChips, summary.NgChips, summary.UnjudgedChips));
                    OperationStartupMetrics.Mark("today-summary-ready");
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
    /// 查询指定时间和记录类别的统计。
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
            var summary = await _resultStore.QueryStatisticsAsync(start, end, ShowSimulationStatistics);
            // 连续切换类别或重新查询时，只应用最后一次请求的结果。
            if (request == _rangeStatisticsRequest)
                RangeSummary = new(summary.CompletedBars, summary.TotalChips, summary.OkChips, summary.NgChips, summary.UnjudgedChips);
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
