using System.Collections.Concurrent;
using System.Windows.Threading;
using BarChip.Common.Models.Csv;
using BarChip.Flow.Operation;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Services.Operation;
using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;
using FileOperation.Csv;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
   private readonly Dictionary<Guid, (int Judged, int Ok)> _stationYield = new();
   private readonly ConcurrentQueue<(string Station, string Message)> _pendingLogs = new();
   private int _logFlushQueued;

   /// <summary>
   /// 等待当前生产任务退出运行状态。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   internal Task WhenIdleAsync() => _runCoordinator.WhenIdleAsync();

   /// <summary>
   /// 获取独立工位的待测摘要，包含已排队的 Bar。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>当前选择中该工位未在执行的 Bar。</returns>
   private IEnumerable<OperationBarViewModel> PendingBars(OperationStationViewModel station) => Bars.Where(bar =>
      IsBarIncludedInSelection(bar) && !bar.Stages.Any(stage => stage.StationId == station.Id
         && stage.State is OperationState.Running or OperationState.Paused or OperationState.Stopping));

   /// <summary>
   /// 判断当前选择和设备状态是否允许开始测试。
   /// </summary>
   private bool CanStart() => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && HasValidMagazineSelection && !_savingSettings && !_switchingModel && !_context.IsSavingRunStructure && Stations.Count > 0 && (IsIndependent
      ? Stations.Any(CanStartStation) : !IsBusy && Bars.Any(IsBarIncludedInSelection));

   /// <summary>
   /// 判断指定工位是否允许开始测试。
   /// </summary>
   internal bool CanStartStation(OperationStationViewModel station) => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations") && IsReady && HasValidMagazineSelection && !_savingSettings && !_switchingModel && !_context.IsSavingRunStructure && IsIndependent
      && Stations.Contains(station) && !_runCoordinator.IsStationRunning(station.Id) && Bars.Any(IsBarIncludedInSelection);

   internal int ManualChipCount => _context.SavedChipsPerBar;

   internal bool CanStartManualStation(OperationStationViewModel station)
      => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations")
         && IsReady && !_savingSettings && !_switchingModel && !_context.IsSavingRunStructure
         && Stations.Contains(station) && !_runCoordinator.IsStationRunning(station.Id)
         && (IsIndependent || !_runCoordinator.IsBusy);

   internal bool CanPauseStation(OperationStationViewModel station) => _runCoordinator.CanPauseStation(station.Id);
   internal bool CanResumeStation(OperationStationViewModel station) => _runCoordinator.CanResumeStation(station.Id);
   internal bool CanToggleStationPauseResume(OperationStationViewModel station)
      => CanPauseStation(station) || CanResumeStation(station);
   internal bool CanStopStation(OperationStationViewModel station) => _runCoordinator.CanStopStation(station.Id);
   private bool CanPause() => _runCoordinator.CanPauseAll();
   private bool CanResume() => _runCoordinator.CanResumeAll();
   private bool CanStop() => _runCoordinator.CanStopAll();

   /// <summary>
   /// 启动当前选择的生产测试。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanStart), AllowConcurrentExecutions = true)]
   private async Task StartAsync()
   {
      if (IsIndependent) await Task.WhenAll(Stations.Where(CanStartStation).ToArray().Select(StartStationAsync));
      else if (CanStart()) await _runCoordinator.StartJobAsync(Guid.Empty, Stations.ToArray(), Bars.Where(IsBarIncludedInSelection).ToArray());
   }

   /// <summary>
   /// 启动指定工位的测试。
   /// </summary>
   internal Task StartStationAsync(OperationStationViewModel station) => CanStartStation(station)
      ? _runCoordinator.StartJobAsync(station.Id, new[] { station }, Bars.Where(IsBarIncludedInSelection).ToArray())
      : Task.CompletedTask;

   internal async Task StartManualStationAsync(OperationStationViewModel station)
   {
      if (!CanStartManualStation(station)
          || station.ManualBarNoError is not null || station.ManualChipNoError is not null) return;
      var barNo = station.ManualBarNo.Trim();
      var chipCount = ManualChipCount;
      var mode = station.ManualMode;
      var chipNumber = mode == ManualTestMode.SingleChip
         ? int.Parse(station.ManualChipNumber, System.Globalization.CultureInfo.InvariantCulture) : 0;
      if (!station.ManualDebugNodes.Any(node => node.IsSelected))
      {
         BarChip.Share.Services.GrowlNotificationService.Default.Warning(
            Language.LangService.Instance.GetValue("UiManualDebugItemRequired"));
         return;
      }
      var executionFilter = station.CreateManualExecutionFilter();
      try
      {
         var barId = await _resultStore.GetOrCreateManualBarIdAsync(barNo);
         var bar = new OperationBarViewModel(0, chipCount, "", default)
         {
            Id = barId,
            Name = barNo,
            Mode = OperationMode.Independent,
            DisplayStationId = station.Id
         };
         bar.Stages.Add(new(station.Id, station.Name));
         await _runCoordinator.StartJobAsync(station.Id, [station], [bar],
            new ManualTestRequest(barNo, barId, mode, chipNumber, executionFilter));
      }
      catch (Exception ex)
      {
         var message = Language.LangService.Instance.TranslateMessage(ex.GetBaseException().Message);
         Serilog.Log.Error(ex, "启动工位 {StationId} 的手动 Bar 测试失败", station.Id);
         Message = message;
         AddLog(station.Name, message);
      }
   }

   /// <summary>
   /// 记录一颗芯片的测量结果并刷新统计。
   /// </summary>
   private void RecordMeasurement(OperationStationViewModel station, OperationBarViewModel bar, OperationBarStageViewModel stage,
      OperationChipMeasurement measurement, bool refresh = true)
   {
      _roundCurves.Save(new OperationChipCurveSnapshot(
         bar.Id,
         station.Id,
         measurement.Result.TestRunId,
         measurement.ChipNumber,
         measurement.Curves,
         measurement.ChartProgress,
         _roundCurves.GetStationConfigurations(station.Id)));
      station.CompleteChartPreview(measurement);
      var row = new OperationResultRowViewModel(station, bar, measurement);
      _records.Add(row);
      if (_records.Count > 200) _records.RemoveRange(0, _records.Count - 200);
      bar.Chips[measurement.ChipNumber - 1].Records[station.Id] = row;
      stage.CompletedChips++; station.LastCompletedChipNumber = measurement.ChipNumber; station.RecordCount++;
      var counts = _stationYield.GetValueOrDefault(station.Id);
      if (measurement.Passed.HasValue) counts.Judged++;
      if (measurement.Passed == true) counts.Ok++;
      _stationYield[station.Id] = counts;
      station.Yield = counts.Judged == 0 ? "—" : $"{100d * counts.Ok / counts.Judged:F1}%";
      if (refresh)
      {
         bar.RefreshTotals(); RefreshResults();
         if (DetailTab != 0) RefreshCharts();
         NotifyState();
      }
   }

   /// <summary>
   /// 添加运行日志。
   /// </summary>
   private void AddLog(string station, string message)
   {
      Logs.Insert(0, new(DateTimeOffset.Now, station, message));
      while (Logs.Count > 500) Logs.RemoveAt(Logs.Count - 1);
   }

   private void QueueLog(string station, string message)
   {
      _pendingLogs.Enqueue((station, message));
      while (_pendingLogs.Count > 500) _pendingLogs.TryDequeue(out _);
      if (Interlocked.Exchange(ref _logFlushQueued, 1) != 0) return;
      _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
      {
         Interlocked.Exchange(ref _logFlushQueued, 0);
         while (_pendingLogs.TryDequeue(out var item)) AddLog(item.Station, item.Message);
      }));
   }

   [RelayCommand(CanExecute = nameof(CanPause))] private void Pause() => _runCoordinator.PauseAll();
   [RelayCommand(CanExecute = nameof(CanResume))] private void Resume() => _runCoordinator.ResumeAll();
   [RelayCommand(CanExecute = nameof(CanStop))] private void Stop() => _runCoordinator.StopAll();
   internal void PauseStation(OperationStationViewModel s) => _runCoordinator.PauseStation(s.Id);
   internal void ResumeStation(OperationStationViewModel s) => _runCoordinator.ResumeStation(s.Id);
   internal void ToggleStationPauseResume(OperationStationViewModel station)
   {
      if (CanResumeStation(station)) ResumeStation(station);
      else PauseStation(station);
   }
   internal void StopStation(OperationStationViewModel s) => _runCoordinator.StopStation(s.Id);

   #region IOperationRunHost

   Dispatcher IOperationRunHost.UiDispatcher => _dispatcher;
   IReadOnlyList<OperationStationViewModel> IOperationRunHost.AllStations => Stations;
   int IOperationRunHost.DetailTab => DetailTab;
   bool IOperationRunHost.IsConfigurationPending => _configurationPending;
   void IOperationRunHost.SetMessage(string message) => Message = message;
   void IOperationRunHost.AddLog(string station, string message) => AddLog(station, message);
   void IOperationRunHost.QueueLog(string station, string message) => QueueLog(station, message);
   void IOperationRunHost.ResetStationYield(Guid stationId) => _stationYield[stationId] = (0, 0);
   void IOperationRunHost.RecordMeasurement(OperationStationViewModel station, OperationBarViewModel bar,
      OperationBarStageViewModel stage, OperationChipMeasurement measurement, bool refresh)
      => RecordMeasurement(station, bar, stage, measurement, refresh);
   void IOperationRunHost.RefreshResults() => RefreshResults();
   void IOperationRunHost.RefreshCharts() => RefreshCharts();
   void IOperationRunHost.OnPlotTypesChanged() => OnPlotTypesChanged();
   void IOperationRunHost.NotifyState() => NotifyState();
   void IOperationRunHost.OnSessionResultsChanged() => OnSessionResultsChanged();
   void IOperationRunHost.BeginRoundCurves(
      IReadOnlyList<OperationStationViewModel> stations,
      IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, PlotTypeDefinition>> stationPlotConfigs,
      bool clearAll)
   {
      var hadManualPreview = _manualPreviewBar is not null;
      if (hadManualPreview)
      {
         _manualPreviewBar = null;
         RaisePropertyChanged(nameof(ChipDisplayBar));
         _suppressChipCurveApply = true;
         try
         {
            SelectedChip = SelectedBar?.Chips.FirstOrDefault();
         }
         finally { _suppressChipCurveApply = false; }
      }
      if (clearAll)
      {
         _roundCurves.ClearAll();
         foreach (var station in Stations) station.ResetChartPreview();
      }
      else
      {
         foreach (var station in stations)
         {
            _roundCurves.ClearStation(station.Id);
            station.ResetChartPreview();
         }
      }
      foreach (var station in stations)
      {
         if (stationPlotConfigs.TryGetValue(station.Id, out var configs))
            _roundCurves.BeginStationRound(station.Id, configs);
      }
      if (hadManualPreview) ApplySelectedChipCurves();
      else RefreshCharts();
   }
   void IOperationRunHost.OnJobFinished(
      IReadOnlyList<OperationStationViewModel> stations,
      OperationBarViewModel? lastBar,
      int lastChipNumber)
   {
      if (lastBar is not null && !Bars.Contains(lastBar) && lastChipNumber > 0)
      {
         _manualPreviewBar = lastBar;
         RaisePropertyChanged(nameof(ChipDisplayBar));
         var selectedChip = lastBar.Chips.FirstOrDefault(chip => chip.Number == lastChipNumber);
         if (selectedChip is not null)
         {
            _suppressChipCurveApply = true;
            try { SelectedChip = selectedChip; }
            finally { _suppressChipCurveApply = false; }
         }
      }

      if (lastBar is not null && Bars.Contains(lastBar)) SelectBarChip(lastBar, lastChipNumber);
      else ApplySelectedChipCurves();
   }
   CsvFileInfo IOperationRunHost.CaptureCsvFileInfo(ProcessCondition common) => CaptureCsvFileInfo(common);
   Task<CsvDocumentTemplate> IOperationRunHost.LoadCsvTemplateAsync(ProcessCondition common,
      IReadOnlySet<Guid> participatingStations, CancellationToken cancellationToken)
      => LoadCsvTemplateAsync(common, participatingStations, cancellationToken);

   #endregion
}
