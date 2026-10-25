using System.Windows;
using System.ComponentModel;
using System.Collections.Specialized;
using System.Windows.Threading;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Dialog = HandyControl.Controls.Dialog;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
    private DateTime _todayDate = DateTime.Today;
    private DispatcherTimer? _todayTimer;
    public string ActiveModelName => _context.ActiveModel?.Name ?? "—";
    public bool CanOpenModels => CanEdit && _context.Models is not null;
    public ProductionSummary TodaySummary { get; private set => SetProperty(ref field, value); } = new(0, 0, 0, 0, 0);
    public ProductionSummary RangeSummary { get; private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(RangeHasYieldData)); } } = new(0, 0, 0, 0, 0);
    public bool RangeHasYieldData => RangeSummary.OkChips + RangeSummary.NgChips > 0;
    public DateTime RangeStart { get; set => SetProperty(ref field, value); } = DateTime.Today;
    public DateTime RangeEnd { get; set => SetProperty(ref field, value); } = DateTime.Today.AddDays(1).AddSeconds(-1);
    public string StatisticsError { get; private set => SetProperty(ref field, value); } = "";

    [RelayCommand(CanExecute = nameof(CanOpenModels))]
    private async Task OpenModelDialogAsync()
    {
        if (!CanOpenModels) return;
        _ = await Dialog.Show<TestModelDialogView>(token: "HomePage")
            .Initialize<TestModelDialogViewModel>(vm => vm.Initialize(SwitchModelFromDialogAsync))
            .GetResultAsync<bool?>();
    }

    private async Task<bool> SwitchModelFromDialogAsync(Guid id, bool saveChanges)
    {
        if (!CanOpenModels) throw new InvalidOperationException("测试期间不能切换型号。");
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

    private void OnActiveModelChanged(ActiveModelChangedEventArgs args)
    {
        RaisePropertyChanged(nameof(ActiveModelName));
        if (!_initialized) return;
        if (Settings is not null) PropertyChangedEventManager.RemoveHandler(Settings, OnSettingsChanged, "");
        if (_source is not null) CollectionChangedEventManager.RemoveHandler(_source, StationsChanged);
        _source = null;
        foreach (var source in _spectralSources.Values) CollectionChangedEventManager.RemoveHandler(source, SpectralChanged);
        _spectralSources.Clear();
        CloseChart();
        SelectedResult = null;
        SelectedStation = null;
        DetailTab = 0;
        Stations.Clear(); Charts.Clear(); ChartRows.Clear();
        Settings = _context.Condition!.OperationCondition;
        PropertyChangedEventManager.AddHandler(Settings, OnSettingsChanged, "");
        var type = Settings.MagazineTypes.Single(t => t.Id == Settings.SelectedMagazineTypeId);
        PublishMagazine(type, PrepareMagazine(type, Settings.ChipsPerBar, Settings.Mode, $"{_boxSequence + 1:000}"));
        SynchronizeStations();
        RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
        if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
        RefreshResults();
        NotifyState();
    }

    private async Task RefreshTodaySummaryAsync()
    {
        var day = DateTime.Today;
        try
        {
            var start = new DateTimeOffset(day).ToUniversalTime();
            var end = new DateTimeOffset(day.AddDays(1)).ToUniversalTime();
            var summary = await _productionRecords.QueryAsync(start, end);
            TodaySummary = summary;
            _todayDate = day;
            foreach (var name in new[] { nameof(CompletedBars), nameof(CompletedChips), nameof(OkChips), nameof(NgChips),
                nameof(Yield), nameof(HasYieldData) }) RaisePropertyChanged(name);
            if (_todayTimer is null && Application.Current is not null)
            {
                _todayTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
                _todayTimer.Tick += (_, _) => { if (_todayDate != DateTime.Today) _ = RefreshTodaySummaryAsync(); };
                _todayTimer.Start();
            }
        }
        catch (Exception ex) { StatisticsError = "统计加载失败：" + ex.GetBaseException().Message; }
    }

    [RelayCommand]
    private async Task QueryRangeSummaryAsync()
    {
        if (RangeEnd < RangeStart) { StatisticsError = "结束时间不能早于开始时间。"; return; }
        StatisticsError = "";
        try
        {
            var start = new DateTimeOffset(DateTime.SpecifyKind(RangeStart, DateTimeKind.Local)).ToUniversalTime();
            var end = new DateTimeOffset(DateTime.SpecifyKind(RangeEnd, DateTimeKind.Local)).AddSeconds(1).ToUniversalTime();
            RangeSummary = await _productionRecords.QueryAsync(start, end);
        }
        catch (Exception ex) { StatisticsError = "统计查询失败：" + ex.GetBaseException().Message; }
    }

    private void OnProductionRecordSaved()
    {
        _ = RefreshTodaySummaryAsync();
        if (IsYieldOpen) _ = QueryRangeSummaryAsync();
    }

    private void OnProductionRecordFailed(Exception error)
    {
        _persistenceFailed = true;
        Message = "测试记录写入失败，已停止后续测试：" + error.GetBaseException().Message;
        NotifyState();
    }

    public bool CanRetryProductionStorage => _persistenceFailed;
    [RelayCommand(CanExecute = nameof(CanRetryProductionStorage))]
    private async Task RetryProductionStorageAsync()
    {
        try
        {
            await _productionRecords.InitializeAsync();
            foreach (var pending in _pendingRecords.ToArray())
            {
                await Task.Run(() => _productionRecords.Append(pending.Persistent));
                _pendingRecords.Remove(pending);
                RecordMeasurement(pending.Station, pending.Bar, pending.Stage, pending.Common, pending.Measurement, pending.Persistent);
            }
            foreach (var pending in _pendingCompletedBars.ToArray())
            {
                await Task.Run(() => _productionRecords.MarkBarCompleted(pending.BarId, pending.Time));
                _pendingCompletedBars.Remove(pending);
            }
            _persistenceFailed = false;
            Message = "";
            NotifyState();
            OnProductionRecordSaved();
        }
        catch (Exception ex) { OnProductionRecordFailed(ex); }
    }
}
