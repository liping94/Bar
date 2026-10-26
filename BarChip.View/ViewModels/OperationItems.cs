using System.Collections.ObjectModel;
using BarChip.Flow;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Services;
using BarChip.View.Models;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public enum OperationState { Idle, Queued, Running, Paused, Stopping, Completed, Interrupted, Failed }

public sealed record OperationChartRow(IReadOnlyList<OperationChartViewModel> Charts);

public sealed class OperationChartViewModel(string key, string title, string subtitle, string xLabel, string yLabel) : BindableBase
{
   public string Key { get; } = key;
   public string Title { get; } = title;
   public string Subtitle { get; } = subtitle;
   public string XLabel { get; } = xLabel;
   public string YLabel { get; } = yLabel;
   /// <summary>非空时显式覆盖公共应用关系，通常由公共曲线配置统一选择。</summary>
   public string PlotConfigId {get;set=>SetProperty(ref field,value);} = "";
   public string ActionId { get; init; } = "";
   public Guid NodeId { get; init; }
   public int ScanNumber { get; init; } = 1;
   public bool ComparisonEnabled { get; set; } = true;
   public string ComparisonName { get; set; } = "";
   public PlotTypeDefinition? ConfigurationSnapshot { get; set; }
   public PlotTypeDefinition? HistoricalConfiguration { get; set => SetProperty(ref field, value); }
   public IReadOnlyList<OperationCurveSeries> Series { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(HasData)); RaisePropertyChanged(nameof(EmptyMessage)); } } } = Array.Empty<OperationCurveSeries>();
   public bool IsMeasurementComplete { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(EmptyMessage)); } }
   public string EmptyMessage => IsMeasurementComplete ? "本次未返回曲线数据，请检查 Action 的数据提交" : "等待采集数据";
   public bool HasData => Series.Any(s => s.X.Length > 0 && s.X.Length == s.Y.Length);
   public OperationChartViewModel Copy() => new(Key, Title, Subtitle, XLabel, YLabel)
   { Series = Series, PlotConfigId = PlotConfigId, ActionId = ActionId, NodeId = NodeId, ScanNumber = ScanNumber,
     ComparisonEnabled = ComparisonEnabled, ComparisonName = ComparisonName, IsMeasurementComplete = IsMeasurementComplete, ConfigurationSnapshot = ConfigurationSnapshot?.Snapshot(), HistoricalConfiguration = HistoricalConfiguration?.Snapshot() };

}

public sealed class OperationStationViewModel : BindableBase
{
   private readonly OperationViewModel _owner;
   public OperationStationViewModel(StationCondition model, OperationViewModel owner)
   {
      Model = model;
      _owner = owner;
      Temperature = new(owner.UiDispatcher);
      StartCommand = new AsyncRelayCommand(() => owner.StartStationAsync(this), () => owner.CanStartStation(this));
      RetestCommand = new AsyncRelayCommand(() => owner.RetestStationAsync(this), () => owner.CanRetestStation(this));
      PauseCommand = new RelayCommand(() => owner.PauseStation(this), () => owner.CanPauseStation(this));
      ResumeCommand = new RelayCommand(() => owner.ResumeStation(this), () => owner.CanResumeStation(this));
      StopCommand = new RelayCommand(() => owner.StopStation(this), () => owner.CanStopStation(this));
      Synchronize();
   }

   public StationCondition Model { get; }
   public StationTemperatureViewModel Temperature { get; }
   public Guid Id => Model.Id;
   public string Name => string.IsNullOrWhiteSpace(Model.Info?.Description) ? $"工位 {Model.Info?.Index + 1}" : Model.Info.Description;
   public string Number => $"{Model.Info?.Index + 1:00}";
   public string Devices { get; internal set => SetProperty(ref field, value); } = "";
   public OperationState State
   {
      get;
      internal set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(StatusText)); RaisePropertyChanged(nameof(IsBusy)); RefreshCommands();
      }
   }
   public string StatusText => State switch
   {
      OperationState.Running => "测试中", OperationState.Paused => "已暂停", OperationState.Stopping => "停止中",
      OperationState.Completed => "已完成", OperationState.Interrupted => "已中断", OperationState.Failed => "故障",
      OperationState.Queued => "等待中", _ => "待机"
   };
   public bool IsBusy => State is OperationState.Running or OperationState.Paused or OperationState.Stopping or OperationState.Queued;
   public string CurrentStep { get; internal set => SetProperty(ref field, value); } = "";
   public string BarText { get; internal set => SetProperty(ref field, value); } = "—";
   public int ChipNumber { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Progress)); } }
   public int ChipCount { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Progress)); } }
   public double Progress => ChipCount == 0 ? 0 : (double)ChipNumber / ChipCount * 100;
   public int PendingCount { get; internal set => SetProperty(ref field, value); }
   public string PendingBars { get; internal set => SetProperty(ref field, value); } = "";
   public int RecordCount { get; internal set => SetProperty(ref field, value); }
   public string Yield { get; internal set => SetProperty(ref field, value); } = "—";
   public bool IsPinned { get; set => SetProperty(ref field, value); }
   public ObservableCollection<OperationChartViewModel> Charts { get; } = new();
   public IAsyncRelayCommand StartCommand { get; }
   public IAsyncRelayCommand RetestCommand { get; }
   public IRelayCommand PauseCommand { get; }
   public IRelayCommand ResumeCommand { get; }
   public IRelayCommand StopCommand { get; }
   public void RefreshCommands()
   {
      StartCommand.NotifyCanExecuteChanged(); RetestCommand.NotifyCanExecuteChanged(); PauseCommand.NotifyCanExecuteChanged();
      ResumeCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
   }
   public void Synchronize()
   {
      Temperature.Synchronize(Model.TemperatureCondition ??= new());
      RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(Number));
      var definitions = OperationChartInstances.Create(Model, _owner.PlotTypes.GetAll(), _owner.PlotTypes.ActionCatalog);
      var previous = Charts.ToDictionary(c => c.Key);
      Charts.Clear();
      foreach (var chart in definitions)
      {
         if (previous.TryGetValue(chart.Key, out var existing))
         {
            if (existing.Title == chart.Title && existing.Subtitle == chart.Subtitle
                && existing.XLabel == chart.XLabel && existing.YLabel == chart.YLabel)
            {
               existing.PlotConfigId = chart.PlotConfigId;
               existing.ConfigurationSnapshot = chart.ConfigurationSnapshot;
               existing.ComparisonEnabled = chart.ComparisonEnabled;
               existing.ComparisonName = chart.ComparisonName;
               Charts.Add(existing);
               continue;
            }
            chart.Series = existing.Series;
            chart.IsMeasurementComplete = existing.IsMeasurementComplete;
         }
         Charts.Add(chart);
      }
   }
}

public sealed class OperationBarStage(Guid stationId, string name) : BindableBase
{
   public Guid StationId { get; } = stationId;
   public string Name { get; } = name;
   public int CompletedChips { get; internal set => SetProperty(ref field, value); }
   public OperationState State { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(StatusText)); } }
   public bool EndCompleted { get; internal set => SetProperty(ref field, value); }
   public string StatusText => State switch
   {
      OperationState.Running => "测试中", OperationState.Paused => "已暂停", OperationState.Stopping => "停止中",
      OperationState.Completed => "已完成", OperationState.Interrupted => "已中断", OperationState.Failed => "故障",
      OperationState.Queued => "等待中", _ => "待测"
   };
}

public sealed class OperationChipViewModel(int number) : BindableBase
{
   public int Number { get; } = number;
   public string Label => Number.ToString("00");
   public string Verdict { get; internal set => SetProperty(ref field, value); } = "待测";
   public Dictionary<Guid, OperationResultRow> Records { get; } = new();
}

public sealed class OperationBarViewModel(int slot, int chipCount, string box) : BindableBase
{
   public Guid Id { get; } = Guid.NewGuid();
   public string Box { get; } = box;
   public int SlotNumber { get; } = slot;
   public string SlotLabel => SlotNumber.ToString("00");
   public int ChipCount { get; } = chipCount;
   public string Name { get; set => SetProperty(ref field, value); } = $"B{slot:000}";
   public bool IsSelected { get; set => SetProperty(ref field, value); }
   public bool IsLoaded { get; set => SetProperty(ref field, value); } = true;
   public Guid? DisplayStationId { get; internal set; }
   public OperationMode Mode { get; internal set; }
   public OperationState State { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
   public bool HasStarted => Stages.Any(s => s.State is not (OperationState.Idle or OperationState.Queued));
   public bool CanSelect => IsLoaded && Stages.All(s => s.State is not
      (OperationState.Queued or OperationState.Running or OperationState.Paused or OperationState.Stopping));
   public string StatusText { get; internal set => SetProperty(ref field, value); } = "待测";
   public double Progress { get; internal set => SetProperty(ref field, value); }
   public ObservableCollection<OperationBarStage> Stages { get; } = new();
   public ObservableCollection<OperationChipViewModel> Chips { get; } = new(Enumerable.Range(1, chipCount).Select(n => new OperationChipViewModel(n)));
   public int CompletedChips => Chips.Count(c => c.Verdict is "OK" or "NG" or "未判定");
   public int OkChips => Chips.Count(c => c.Verdict == "OK");
   public int NgChips => Chips.Count(c => c.Verdict == "NG");
   public string ChipSummary => $"OK {OkChips} · NG {NgChips} · {CompletedChips}/{ChipCount}";
   internal void RefreshTotals()
   {
      var stage = Mode == OperationMode.Independent ? Stages.FirstOrDefault(s => s.StationId == DisplayStationId) : null;
      foreach (var chip in Chips)
      {
         if (Mode == OperationMode.Independent)
            chip.Verdict = DisplayStationId is { } id && chip.Records.TryGetValue(id, out var record) ? record.Verdict : "待测";
         else if (Stages.Count == 0 || Stages.Any(s => !chip.Records.ContainsKey(s.StationId)))
            chip.Verdict = chip.Records.Count > 0 ? "部分完成" : "待测";
         else chip.Verdict = chip.Records.Values.Any(r => r.Verdict == "NG") ? "NG"
            : chip.Records.Values.All(r => r.Verdict == "OK") ? "OK" : "未判定";
      }
      if (Mode == OperationMode.Independent)
      {
         State = stage?.State ?? OperationState.Idle;
         StatusText = stage?.StatusText ?? "待测";
         Progress = 100d * (stage?.CompletedChips ?? 0) / ChipCount;
      }
      else
      {
         State = new[] { OperationState.Stopping, OperationState.Running, OperationState.Paused, OperationState.Queued,
            OperationState.Failed, OperationState.Interrupted }.FirstOrDefault(state => Stages.Any(s => s.State == state));
         if (State == OperationState.Idle && Stages.Count > 0 && Stages.All(s => s.State == OperationState.Completed)) State = OperationState.Completed;
         var active = Stages.FirstOrDefault(s => s.State == State);
         StatusText = State == OperationState.Completed ? "全部工位完成" : active is null ? "待测"
            : State == OperationState.Running ? $"{active.Name} · {Stages.IndexOf(active) + 1}/{Stages.Count}" : active.StatusText;
         Progress = Stages.Count == 0 ? 0 : 100d * Stages.Sum(s => s.CompletedChips) / (Stages.Count * ChipCount);
      }
      RaisePropertyChanged(nameof(CanSelect));
      RaisePropertyChanged(nameof(CompletedChips)); RaisePropertyChanged(nameof(OkChips));
      RaisePropertyChanged(nameof(NgChips)); RaisePropertyChanged(nameof(ChipSummary));
   }
}

public sealed record OperationResultRow(DateTimeOffset Time, Guid StationId, string StationName,
   OperationBarViewModel Bar, int ChipNumber, OperationMode Mode, string Product, string Batch, string Wafer,
   OperationChipMeasurement Measurement, IReadOnlyList<OperationChartViewModel> Charts)
{
   public string BarName { get; } = Bar.Name;
   public string Slot => $"{Bar.Box} / {Bar.SlotLabel}";
   public string Verdict => Measurement.Passed is true ? "OK" : Measurement.Passed is false ? "NG" : "未判定";
   public string Power => Measurement.Power?.ToString("F3") ?? "—";
   public string Voltage => Measurement.Voltage?.ToString("F3") ?? "—";
   public string Wavelength => Measurement.Wavelength?.ToString("F2") ?? "—";
   public IReadOnlyList<GradeResultPresentation> GradeResults { get; } = Measurement.Grades.Select(g => new GradeResultPresentation(g)).ToArray();
   public string GradeSummary => GradeResults.Count == 0 ? "—" : string.Join(" · ",
      GradeResults.GroupBy(g => g.Result.Status).Select(group => group.Key switch
      {
         GradeMatchStatus.Matched => $"{group.Count()} 项已分档",
         GradeMatchStatus.NG => $"{group.Count()} 项 NG",
         GradeMatchStatus.Conflict => $"{group.Count()} 项冲突",
         _ => $"{group.Count()} 项无效"
      }));
}

public sealed record OperationFilter(string Key, string Name);
public sealed record OperationLog(DateTimeOffset Time, string Station, string Message);
public enum MagazineSelectionMode { Replace, Add, Remove, Toggle, Browse }
public sealed record MagazineSelection(IReadOnlyList<OperationBarViewModel> Bars, MagazineSelectionMode Mode);
