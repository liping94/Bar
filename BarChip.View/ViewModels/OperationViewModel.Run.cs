using System.Windows.Threading;
using BarChip.Flow;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using FlowEngine;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
   private readonly Dictionary<Guid, RunJob> _jobs = new();
   private sealed record PendingProductionRecord(OperationStationViewModel Station, OperationBarViewModel Bar,
      OperationBarStage Stage, ProcessCondition Common, OperationChipMeasurement Measurement, ProductionTestRecord Persistent);
   private readonly List<PendingProductionRecord> _pendingRecords = new();
   private readonly List<(Guid BarId, DateTimeOffset Time)> _pendingCompletedBars = new();
   private sealed class RunJob(Guid key, OperationStationViewModel[] stations)
   {
      public Guid Key { get; } = key;
      public OperationStationViewModel[] Stations { get; } = stations;
      public CancellationTokenSource Cancellation { get; } = new();
      public Dictionary<Guid, ProcessRunner<OperationRunData>> Runners { get; } = new();
      public Dictionary<Guid, OperationBarViewModel> ActiveBars { get; } = new();
      public volatile bool Paused;
      public TaskCompletionSource<bool>? ResumeSignal;
      public Task Completion { get; set; } = Task.CompletedTask;
   }
   private sealed class Callback<T>(Action<T> callback) : IProgress<T>
   {
      public void Report(T value) => callback(value);
   }
   private sealed class RunLogger(Action<FlowLogEntry> callback) : IFlowLogger
   {
      public void Log(FlowLogEntry entry) => callback(entry);
   }
   internal Task WhenIdleAsync() => Task.WhenAll(_jobs.Values.Select(j => j.Completion));
   private IEnumerable<OperationBarViewModel> PendingBars(OperationStationViewModel station, bool includeQueued = false) => Bars.Where(bar =>
      bar.IsSelected && bar.IsLoaded && bar.Mode == Settings?.Mode && (bar.Stages.Count == 0 || bar.Stages.Any(stage =>
         stage.StationId == station.Id && (stage.State == OperationState.Idle || includeQueued && stage.State == OperationState.Queued))));
   private bool CanStart() => IsReady && !_savingSettings && !_switchingModel && !_persistenceFailed && Stations.Count > 0 && (IsIndependent
      ? Stations.Any(CanStartStation) : !IsBusy && Bars.Any(b => b.IsSelected && CanSelectBar(b) && b.State == OperationState.Idle));
   internal bool CanStartStation(OperationStationViewModel station) => IsReady && !_savingSettings && !_switchingModel && !_persistenceFailed && IsIndependent
      && Stations.Contains(station) && !_jobs.ContainsKey(station.Id) && PendingBars(station).Any();
   private IEnumerable<OperationBarViewModel> RetestBars(OperationStationViewModel? station = null) => Bars.Where(bar =>
      bar.IsSelected && bar.IsLoaded && bar.Mode == Settings?.Mode && bar.Stages.Any(stage =>
         (station is null || stage.StationId == station.Id)
         && stage.State is OperationState.Completed or OperationState.Interrupted or OperationState.Failed));
   private bool CanRetest() => IsReady && !_savingSettings && !_switchingModel && !_persistenceFailed && !IsBusy && Stations.Count > 0 && RetestBars().Any();
   internal bool CanRetestStation(OperationStationViewModel station) => IsReady && !_savingSettings && !_switchingModel && !_persistenceFailed && IsIndependent
      && Stations.Contains(station) && !_jobs.ContainsKey(station.Id) && RetestBars(station).Any();
   internal bool CanPauseStation(OperationStationViewModel station) => IsIndependent
      && _jobs.TryGetValue(station.Id, out var job) && !job.Paused && !job.Cancellation.IsCancellationRequested;
   internal bool CanResumeStation(OperationStationViewModel station) => IsIndependent
      && _jobs.TryGetValue(station.Id, out var job) && job.Paused && !job.Cancellation.IsCancellationRequested;
   internal bool CanStopStation(OperationStationViewModel station) => IsIndependent
      && _jobs.TryGetValue(station.Id, out var job) && !job.Cancellation.IsCancellationRequested;
   private bool CanPause() => _jobs.Values.Any(j => !j.Paused && !j.Cancellation.IsCancellationRequested);
   private bool CanResume() => _jobs.Values.Any(j => j.Paused && !j.Cancellation.IsCancellationRequested);
   private bool CanStop() => _jobs.Values.Any(j => !j.Cancellation.IsCancellationRequested);

   [RelayCommand(CanExecute = nameof(CanStart), AllowConcurrentExecutions = true)]
   private async Task StartAsync()
   {
      if (IsIndependent) await Task.WhenAll(Stations.Where(CanStartStation).ToArray().Select(StartStationAsync));
      else if (CanStart()) await StartJobAsync(Guid.Empty, Stations.ToArray(), Bars.Where(b => b.IsSelected && CanSelectBar(b) && b.State == OperationState.Idle).ToArray());
   }
   [RelayCommand(CanExecute = nameof(CanRetest))]
   private async Task RetestAsync()
   {
      if (!CanRetest()) return;
      if (IsIndependent) await Task.WhenAll(Stations.Where(CanRetestStation).ToArray().Select(RetestStationAsync));
      else await StartJobAsync(Guid.Empty, Stations.ToArray(), RetestBars().ToArray());
   }
   internal Task RetestStationAsync(OperationStationViewModel station) => CanRetestStation(station)
      ? StartJobAsync(station.Id, new[] { station }, RetestBars(station).ToArray())
      : Task.CompletedTask;
   internal Task StartStationAsync(OperationStationViewModel station) => CanStartStation(station)
      ? StartJobAsync(station.Id, new[] { station }, PendingBars(station).ToArray())
      : Task.CompletedTask;

   private async Task StartJobAsync(Guid key, OperationStationViewModel[] stations, OperationBarViewModel[] bars)
   {
      // 快照在 UI 线程捕获；锁定范围后在后台校验、执行，避免脚本编译阻塞首页。
      ProcessCondition common;
      try { common = FlowEditorServices.CaptureSnapshot(_context.Condition!); }
      catch (Exception ex) { Message = ex.GetBaseException().Message; return; }
      var snapshots = stations.Select(s => common.StationConditions.Single(c => c.Id == s.Id)).ToArray();
      var job = new RunJob(key, stations);
      var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      job.Completion = completion.Task;
      // 范围全工位共用，只预占本任务的工位阶段；其它独立工位仍可执行同一批孔位。
      _jobs.Add(key, job);
      var queuedStates = new Dictionary<OperationBarStage, OperationState>();
      foreach (var bar in bars)
      {
         if (bar.Stages.Count == 0)
            foreach (var station in Stations) bar.Stages.Add(new(station.Id, station.Name));
         foreach (var stage in bar.Stages.Where(s => stations.Any(station => station.Id == s.StationId)))
         {
            queuedStates[stage] = stage.State;
            stage.State = OperationState.Queued;
         }
         bar.RefreshTotals();
      }
      foreach (var station in stations) { station.State = OperationState.Queued; station.CurrentStep = "准备流程"; }
      NotifyState(); Message = "";
      try
      {
         var execution = await _execution.GetAsync().WaitAsync(job.Cancellation.Token);
         await Task.Run(() => { foreach (var snapshot in snapshots) execution.Validate(snapshot, job.Cancellation.Token); });
         job.Cancellation.Token.ThrowIfCancellationRequested();
         // 模式控制整根 Bar 的工位流程。依次模式整根走完所有工位后才领取下一根；
         // 独立模式每个 job 只有一个工位，使用同一份孔位范围，各自保存阶段和测量记录。
         foreach (var bar in bars.OrderBy(b => b.SlotNumber)) await RunBarAsync(bar);

         async Task RunBarAsync(OperationBarViewModel bar)
         {
            try
            {
               for (var i = 0; i < stations.Length; i++)
               {
                  var station = stations[i]; var stage = bar.Stages.Single(s => s.StationId == station.Id);
                  var started = false;
                  DispatcherTimer? curveTimer = null;
                  try
                  {
                     if (job.Paused && job.ResumeSignal is { } signal) await signal.Task.WaitAsync(job.Cancellation.Token);
                     job.Cancellation.Token.ThrowIfCancellationRequested();
                     // 仅在该阶段真正开始时重置最新结果；历史记录与其它独立工位保持原样。
                     stage.CompletedChips = 0; stage.EndCompleted = false;
                     foreach (var chip in bar.Chips) chip.Records.Remove(station.Id);
                     started = true; stage.State = station.State = OperationState.Running;
                     bar.RefreshTotals();
                     station.BarText = $"孔位 {bar.SlotLabel} · {bar.Name}";
                     station.ChipCount = bar.ChipCount; station.ChipNumber = 0;
                     foreach (var chart in station.Charts)
                     {
                        chart.Series = Array.Empty<OperationCurveSeries>();
                        chart.IsMeasurementComplete = false;
                        chart.HistoricalConfiguration = chart.ConfigurationSnapshot?.Snapshot();
                     }
                     job.ActiveBars[station.Id] = bar; NotifyState();
                     var data = new OperationRunData(station.Id, bar.Id, bar.Name, bar.SlotNumber, bar.ChipCount,
                        OperationExecutionService.SpectralPoints(snapshots[i]));
                     var progress = new Callback<FlowNodeRunProgress>(p => OnUi(() =>
                     {
                        if (p.State == FlowNodeRunState.Running) station.CurrentStep = p.Name;
                     }));
                     var logger = new RunLogger(entry => OnUi(() => AddLog(station.Name, entry.Message)));
                     var records = new Callback<OperationChipMeasurement>(m =>
                     {
                        ProductionTestRecord? persisted = null;
                        OnUi(() => persisted = CreateProductionRecord(station, bar, common, m));
                        try { _productionRecords.Append(persisted!); }
                        catch (Exception ex)
                        {
                           OnUi(() => { _pendingRecords.Add(new(station, bar, stage, common, m, persisted!)); OnProductionRecordFailed(ex); });
                           throw;
                        }
                        OnUi(() => RecordMeasurement(station, bar, stage, common, m, persisted!));
                     });
                     var runner = await Task.Run(() => execution.CreateRunner(snapshots[i], common, progress, logger, records, job.Cancellation.Token));
                     job.Runners[station.Id] = runner;
                     // 采集端只累积点，UI 每 100 ms 取一次有变化的快照，避免每点复制数组或排队刷新。
                     // 定时器与本次工位/Bar 运行同生共灭，没有跨 Chip、跨任务滞留的预览回调。
                     long curveVersion = -1;
                     curveTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(100) };
                     curveTimer.Tick += (_, _) =>
                     {
                        if (job.Cancellation.IsCancellationRequested || data.CaptureCurveUpdate(ref curveVersion) is not { } update) return;
                        foreach (var chart in station.Charts)
                        {
                           chart.Series = update.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>();
                           chart.IsMeasurementComplete = update.ChipNumber <= station.ChipNumber;
                        }
                        // 历史页继续显示选中的完成记录，预览不新增记录，也不影响良率。
                        if (DetailTab == 2) RefreshCharts();
                     };
                     curveTimer.Start();
                     runner.Control.StateChanged += (_, state) =>
                     {
                        if (state == FlowExecutionState.Running && job.Paused) TryControl(runner.Control, true);
                     };
                     var result = await Task.Run(() => runner.RunAsync(data, job.Cancellation.Token));
                     if (result.State == FlowExecutionState.Cancelled) throw new OperationCanceledException(job.Cancellation.Token);
                     if (result.State != FlowExecutionState.Completed) throw result.Error ?? new InvalidOperationException("流程执行失败。");
                     stage.State = station.State = OperationState.Completed; stage.EndCompleted = true;
                     station.CurrentStep = "结束处理完成";
                  }
                  catch
                  {
                     if (started || key == Guid.Empty && bar.Stages.Any(s => s.State == OperationState.Completed))
                     {
                        stage.State = station.State = job.Cancellation.IsCancellationRequested ? OperationState.Interrupted : OperationState.Failed;
                        station.CurrentStep = job.Cancellation.IsCancellationRequested ? "已停止" : "执行失败";
                     }
                     throw;
                  }
                  finally
                  {
                     curveTimer?.Stop();
                     job.Runners.Remove(station.Id); job.ActiveBars.Remove(station.Id);
                  }
               }
            }
            finally
            {
               bar.RefreshTotals(); NotifyState();
               if (bar.Stages.Count > 0 && bar.Stages.All(s => s.State == OperationState.Completed))
               {
                  try { await Task.Run(() => _productionRecords.MarkBarCompleted(bar.Id, DateTimeOffset.UtcNow)); OnProductionRecordSaved(); }
                  catch (Exception ex) { _pendingCompletedBars.Add((bar.Id, DateTimeOffset.UtcNow)); OnProductionRecordFailed(ex); }
               }
            }
         }
      }
      catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested) { }
      catch (Exception ex)
      {
         if (!_persistenceFailed) Message = ex.GetBaseException().Message;
         AddLog("运行", Message);
      }
      finally
      {
         foreach (var bar in bars)
         {
            foreach (var stage in bar.Stages.Where(s => s.State == OperationState.Queued && stations.Any(station => station.Id == s.StationId)))
               stage.State = queuedStates[stage];
            if (bar.Stages.All(s => s.State == OperationState.Idle)) bar.Stages.Clear();
            bar.RefreshTotals();
         }
         foreach (var station in stations.Where(s => s.State is OperationState.Queued or OperationState.Paused or OperationState.Stopping))
         { station.State = OperationState.Idle; station.CurrentStep = ""; }
         _jobs.Remove(key); job.Cancellation.Dispose(); NotifyState();
         foreach (var station in stations)
            foreach (var chart in station.Charts) chart.HistoricalConfiguration = null;
         if (!IsBusy && _configurationPending) OnPlotTypesChanged();
         RefreshCharts();
         completion.TrySetResult(true);
      }
   }
   private ProductionTestRecord CreateProductionRecord(OperationStationViewModel station, OperationBarViewModel bar,
      ProcessCondition common, OperationChipMeasurement measurement) => new(
      Guid.NewGuid(), DateTimeOffset.UtcNow, _context.ActiveModel?.Id ?? Guid.Empty, _context.ActiveModel?.Code ?? "DEFAULT",
      bar.Id, bar.Box, bar.SlotNumber, bar.Name, measurement.ChipNumber, bar.ChipCount,
      bar.Mode == OperationMode.Independent ? new[] { station.Id } : common.StationConditions.Select(s => s.Id).ToArray(),
      station.Id, station.Name, (int)bar.Mode, measurement.Passed,
      measurement.Power, measurement.Voltage, measurement.Wavelength, common.OperationCondition.Product,
      common.OperationCondition.Batch, common.OperationCondition.Wafer,
      Newtonsoft.Json.JsonConvert.SerializeObject(measurement.Grades));

   private void RecordMeasurement(OperationStationViewModel station, OperationBarViewModel bar, OperationBarStage stage,
      ProcessCondition common, OperationChipMeasurement measurement, ProductionTestRecord persisted)
   {
      foreach (var chart in station.Charts) chart.IsMeasurementComplete = true;
      var row = new OperationResultRow(persisted.TimeUtc.ToLocalTime(), station.Id, station.Name, bar, measurement.ChipNumber,
         bar.Mode, common.OperationCondition.Product, common.OperationCondition.Batch, common.OperationCondition.Wafer,
         measurement, station.Charts.Select(c => c.Copy()).ToArray());
      _records.Add(row); bar.Chips[measurement.ChipNumber - 1].Records[station.Id] = row;
      stage.CompletedChips++; station.ChipNumber = measurement.ChipNumber; station.RecordCount++;
      var judged = _records.Where(r => r.StationId == station.Id)
         .GroupBy(r => (r.Bar.Id, r.ChipNumber)).Select(g => g.Last()).Where(r => r.Measurement.Passed.HasValue).ToArray();
      station.Yield = judged.Length == 0 ? "—" : $"{100d * judged.Count(r => r.Measurement.Passed == true) / judged.Length:F1}%";
      foreach (var chart in station.Charts) chart.Series = measurement.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>();
      bar.RefreshTotals(); RefreshResults();
      if (DetailTab != 0) RefreshCharts();
      NotifyState();
      OnProductionRecordSaved();
   }
   private void AddLog(string station, string message)
   {
      Logs.Insert(0, new(DateTimeOffset.Now, station, message));
      while (Logs.Count > 500) Logs.RemoveAt(Logs.Count - 1);
   }
   private void OnUi(Action action) => _dispatcher.Invoke(action);
   private static void TryControl(ProcessExecutionControl control, bool pause)
   {
      try
      {
         if (pause && control.State == FlowExecutionState.Running) control.Pause();
         else if (!pause && control.State == FlowExecutionState.Paused) control.Resume();
      }
      catch (InvalidOperationException) when (control.State is FlowExecutionState.Completed or FlowExecutionState.Cancelled or FlowExecutionState.Failed) { }
   }
   private void SetPaused(RunJob job, bool paused)
   {
      if (job.Cancellation.IsCancellationRequested || job.Paused == paused) return;
      job.Paused = paused;
      if (paused) job.ResumeSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
      else job.ResumeSignal?.TrySetResult(true);
      foreach (var pair in job.Runners) TryControl(pair.Value.Control, paused);
      foreach (var station in job.Stations.Where(s => !job.ActiveBars.ContainsKey(s.Id)
         && s.State is OperationState.Queued or OperationState.Paused))
         station.State = paused ? OperationState.Paused : OperationState.Queued;
      foreach (var pair in job.ActiveBars)
      {
         var state = paused ? OperationState.Paused : OperationState.Running;
         pair.Value.Stages.Single(s => s.StationId == pair.Key).State = state;
         var station = job.Stations.Single(s => s.Id == pair.Key); station.State = state;
         pair.Value.RefreshTotals();
      }
      NotifyState();
   }
   private void Cancel(RunJob job)
   {
      job.Cancellation.Cancel(); job.ResumeSignal?.TrySetResult(true);
      foreach (var pair in job.Runners) pair.Value.Control.Stop();
      foreach (var station in job.Stations.Where(s => s.IsBusy)) station.State = OperationState.Stopping;
      foreach (var pair in job.ActiveBars)
      {
         pair.Value.Stages.Single(s => s.StationId == pair.Key).State = OperationState.Stopping;
         pair.Value.RefreshTotals();
      }
      NotifyState();
   }
   [RelayCommand(CanExecute = nameof(CanPause))] private void Pause() { foreach (var j in _jobs.Values) SetPaused(j, true); }
   [RelayCommand(CanExecute = nameof(CanResume))] private void Resume() { foreach (var j in _jobs.Values) SetPaused(j, false); }
   [RelayCommand(CanExecute = nameof(CanStop))] private void Stop() { foreach (var j in _jobs.Values) Cancel(j); }
   internal void PauseStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) SetPaused(j, true); }
   internal void ResumeStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) SetPaused(j, false); }
   internal void StopStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) Cancel(j); }
}
