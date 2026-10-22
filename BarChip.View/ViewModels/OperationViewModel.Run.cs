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
   private sealed class RunJob(Guid key)
   {
      public Guid Key { get; } = key;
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
   private bool CanStart() => IsReady && !_savingSettings && Stations.Count > 0 && (IsIndependent
      ? Stations.Any(CanStartStation) : !IsBusy && Bars.Any(b => b.IsSelected && b.CanSelect));
   internal bool CanStartStation(OperationStationViewModel station) => IsReady && !_savingSettings && IsIndependent
      && !_jobs.ContainsKey(station.Id) && Bars.Any(b => b.IsSelected && b.CanSelect && b.AssignedStationId == station.Id);
   private bool CanPause() => _jobs.Values.Any(j => !j.Paused && !j.Cancellation.IsCancellationRequested);
   private bool CanResume() => _jobs.Values.Any(j => j.Paused && !j.Cancellation.IsCancellationRequested);
   private bool CanStop() => _jobs.Values.Any(j => !j.Cancellation.IsCancellationRequested);

   [RelayCommand(CanExecute = nameof(CanStart))]
   private async Task StartAsync()
   {
      if (IsIndependent) await Task.WhenAll(Stations.Where(CanStartStation).ToArray().Select(StartStationAsync));
      else if (CanStart()) await StartJobAsync(Guid.Empty, Stations.ToArray(), Bars.Where(b => b.IsSelected && b.CanSelect).ToArray());
   }
   internal Task StartStationAsync(OperationStationViewModel station) => CanStartStation(station)
      ? StartJobAsync(station.Id, new[] { station }, Bars.Where(b => b.IsSelected && b.CanSelect && b.AssignedStationId == station.Id).ToArray())
      : Task.CompletedTask;

   private async Task StartJobAsync(Guid key, OperationStationViewModel[] stations, OperationBarViewModel[] bars)
   {
      // 快照在 UI 线程捕获；锁定范围后在后台校验、执行，避免脚本编译阻塞首页。
      ProcessCondition common;
      try { common = FlowEditorServices.CaptureSnapshot(_context.Condition!); }
      catch (Exception ex) { Message = ex.GetBaseException().Message; return; }
      var snapshots = stations.Select(s => common.StationConditions.Single(c => c.Id == s.Id)).ToArray();
      var job = new RunJob(key);
      _jobs.Add(key, job); NotifyState(); Message = "";
      var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      job.Completion = completion.Task;
      try
      {
         var execution = await _execution.GetAsync();
         await Task.Run(() => { foreach (var snapshot in snapshots) execution.Validate(snapshot, job.Cancellation.Token); });
         job.Cancellation.Token.ThrowIfCancellationRequested();
         foreach (var bar in bars)
         {
            bar.Mode = common.OperationCondition.Mode; bar.Stages.Clear();
            foreach (var station in stations) bar.Stages.Add(new(station.Id, station.Name));
            bar.State = OperationState.Queued; bar.StatusText = "等待中";
         }
         var gates = stations.ToDictionary(s => s.Id, _ => new SemaphoreSlim(1));
         var failedStations = new HashSet<Guid>();
         try { await Task.WhenAll(bars.OrderBy(b => b.SlotNumber).Select(RunBarAsync)); }
         finally { foreach (var gate in gates.Values) gate.Dispose(); }

         async Task RunBarAsync(OperationBarViewModel bar)
         {
            var started = false;
            try
            {
               for (var i = 0; i < stations.Length; i++)
               {
                  var station = stations[i]; var stage = bar.Stages[i];
                  await gates[station.Id].WaitAsync(job.Cancellation.Token);
                  try
                  {
                     if (job.Paused && job.ResumeSignal is { } signal) await signal.Task.WaitAsync(job.Cancellation.Token);
                     job.Cancellation.Token.ThrowIfCancellationRequested();
                     if (failedStations.Contains(station.Id)) throw new InvalidOperationException($"{station.Name} 故障，等待处理。");
                     started = true; bar.State = stage.State = station.State = OperationState.Running;
                     bar.StatusText = station.Name; station.BarText = $"孔位 {bar.SlotLabel} · {bar.Name}";
                     station.ChipCount = bar.ChipCount; station.ChipNumber = 0;
                     foreach (var chart in station.Charts) chart.Series = Array.Empty<OperationCurveSeries>();
                     job.ActiveBars[station.Id] = bar; NotifyState();
                     var data = new OperationRunData(station.Id, bar.Id, bar.Name, bar.SlotNumber, bar.ChipCount,
                        OperationExecutionService.SpectralPoints(snapshots[i]));
                     var progress = new Callback<FlowNodeRunProgress>(p => OnUi(() =>
                     {
                        if (p.State == FlowNodeRunState.Running) station.CurrentStep = p.Name;
                     }));
                     var logger = new RunLogger(entry => OnUi(() => AddLog(station.Name, entry.Message)));
                     var records = new Callback<OperationChipMeasurement>(m => OnUi(() => RecordMeasurement(station, bar, stage, common, m)));
                     var runner = await Task.Run(() => execution.CreateRunner(snapshots[i], common, progress, logger, records, job.Cancellation.Token));
                     job.Runners[station.Id] = runner;
                     runner.Control.StateChanged += (_, state) =>
                     {
                        if (state == FlowExecutionState.Running && job.Paused) TryControl(runner.Control, true);
                     };
                     var result = await Task.Run(() => runner.RunAsync(data, job.Cancellation.Token));
                     if (result.State == FlowExecutionState.Cancelled) throw new OperationCanceledException(job.Cancellation.Token);
                     if (result.State != FlowExecutionState.Completed)
                     {
                        failedStations.Add(station.Id);
                        throw result.Error ?? new InvalidOperationException("流程执行失败。");
                     }
                     stage.State = station.State = OperationState.Completed; stage.EndCompleted = true;
                     station.CurrentStep = "结束处理完成";
                  }
                  catch
                  {
                     if (started)
                     {
                        stage.State = station.State = job.Cancellation.IsCancellationRequested ? OperationState.Interrupted : OperationState.Failed;
                        station.CurrentStep = job.Cancellation.IsCancellationRequested ? "已停止" : "执行失败";
                     }
                     throw;
                  }
                  finally
                  {
                     job.Runners.Remove(station.Id); job.ActiveBars.Remove(station.Id); gates[station.Id].Release();
                  }
               }
               bar.State = OperationState.Completed; bar.StatusText = "已完成";
            }
            catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested)
            { bar.State = started ? OperationState.Interrupted : OperationState.Idle; bar.StatusText = started ? "已中断" : "待测"; }
            catch (Exception ex)
            { bar.State = started ? OperationState.Failed : OperationState.Idle; bar.StatusText = started ? "故障" : "待测"; Message = ex.GetBaseException().Message; AddLog(bar.Name, Message); }
            finally { if (!started) bar.Stages.Clear(); bar.RefreshTotals(); NotifyState(); }
         }
      }
      catch (OperationCanceledException) when (job.Cancellation.IsCancellationRequested) { }
      catch (Exception ex) { Message = ex.GetBaseException().Message; AddLog("运行", Message); }
      finally
      {
         _jobs.Remove(key); job.Cancellation.Dispose(); NotifyState();
         if (!IsBusy && _configurationPending) SynchronizeStations();
         completion.TrySetResult(true);
      }
   }
   private void RecordMeasurement(OperationStationViewModel station, OperationBarViewModel bar, OperationBarStage stage,
      ProcessCondition common, OperationChipMeasurement measurement)
   {
      var row = new OperationResultRow(DateTimeOffset.Now, station.Id, station.Name, bar, measurement.ChipNumber,
         bar.Mode, common.OperationCondition.Product, common.OperationCondition.Batch, common.OperationCondition.Wafer,
         measurement, station.Charts.Select(c => new OperationChartViewModel(c.Key, c.Title, c.Subtitle, c.XLabel, c.YLabel)).ToArray());
      _records.Add(row); bar.Chips[measurement.ChipNumber - 1].Records[station.Id] = row;
      stage.CompletedChips++; station.ChipNumber = measurement.ChipNumber; station.RecordCount++;
      var judged = _records.Where(r => r.StationId == station.Id && r.Measurement.Passed.HasValue).ToArray();
      station.Yield = judged.Length == 0 ? "—" : $"{100d * judged.Count(r => r.Measurement.Passed == true) / judged.Length:F1}%";
      foreach (var chart in station.Charts) chart.Series = measurement.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>();
      bar.RefreshTotals(); RefreshResults();
      if (DetailTab != 0) RefreshCharts();
      NotifyState();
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
      foreach (var pair in job.ActiveBars)
      {
         var state = paused ? OperationState.Paused : OperationState.Running;
         pair.Value.State = state; pair.Value.Stages.Single(s => s.StationId == pair.Key).State = state;
         Stations.Single(s => s.Id == pair.Key).State = state;
      }
      NotifyState();
   }
   private void Cancel(RunJob job)
   {
      job.Cancellation.Cancel(); job.ResumeSignal?.TrySetResult(true);
      foreach (var pair in job.Runners) pair.Value.Control.Stop();
      foreach (var id in job.ActiveBars.Keys) Stations.Single(s => s.Id == id).State = OperationState.Stopping;
      NotifyState();
   }
   [RelayCommand(CanExecute = nameof(CanPause))] private void Pause() { foreach (var j in _jobs.Values) SetPaused(j, true); }
   [RelayCommand(CanExecute = nameof(CanResume))] private void Resume() { foreach (var j in _jobs.Values) SetPaused(j, false); }
   [RelayCommand(CanExecute = nameof(CanStop))] private void Stop() { foreach (var j in _jobs.Values) Cancel(j); }
   internal void PauseStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) SetPaused(j, true); }
   internal void ResumeStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) SetPaused(j, false); }
   internal void StopStation(OperationStationViewModel s) { if (_jobs.TryGetValue(s.Id, out var j)) Cancel(j); }
}
