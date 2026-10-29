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

/// <summary>
/// 生产页同一行中展示的图表集合。
/// </summary>
/// <param name="Charts">图表集合。</param>
public sealed record OperationChartRow(IReadOnlyList<OperationChartViewModel> Charts);

/// <summary>
/// 初始化 OperationChartViewModel 实例。
/// </summary>
/// <param name="key">用于查找或绑定的键。</param>
/// <param name="title">标题。</param>
/// <param name="subtitle">副标题。</param>
/// <param name="xLabel">横坐标标签。</param>
/// <param name="yLabel">纵坐标标签。</param>
public sealed class OperationChartViewModel(string key, string title, string subtitle, string xLabel, string yLabel) : BarChip.Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 由动作、节点、扫描次数及测量点生成的运行图表键。
   /// </summary>
   public string Key { get; } = key;
   /// <summary>
   /// 标题。
   /// </summary>
   public string Title { get; } = title;
   /// <summary>
   /// 副标题。
   /// </summary>
   public string Subtitle { get; } = subtitle;
   /// <summary>
   /// 横坐标标签。
   /// </summary>
   public string XLabel { get; } = xLabel;
   /// <summary>
   /// 纵坐标标签。
   /// </summary>
   public string YLabel { get; } = yLabel;
   /// <summary>
   /// 所属工位的曲线配置及其稳定类型身份。
   /// </summary>
   public PlotTypeConfigurationService? PlotTypes { get; init; }
   /// <summary>
   /// 图表所引用的曲线类型配置标识。
   /// </summary>
   public string PlotConfigId {get;set=>SetProperty(ref field,value);} = "";
   /// <summary>
   /// 动作目录中的稳定标识。
   /// </summary>
   public string ActionId { get; init; } = "";
   /// <summary>
   /// 流程节点标识。
   /// </summary>
   public Guid NodeId { get; init; }
   /// <summary>
   /// 当前扫描次数，从 1 开始。
   /// </summary>
   public int ScanNumber { get; init; } = 1;
   /// <summary>
   /// 是否允许参与曲线对比。
   /// </summary>
   public bool ComparisonEnabled { get; set; } = true;
   /// <summary>
   /// 对比类型名称。
   /// </summary>
   public string ComparisonName { get; set; } = "";
   /// <summary>
   /// 运行开始时捕获的配置快照。
   /// </summary>
   public PlotTypeDefinition? ConfigurationSnapshot { get; set; }
   /// <summary>
   /// 历史记录保留的曲线配置。
   /// </summary>
   public PlotTypeDefinition? HistoricalConfiguration { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 曲线系列配置集合。
   /// </summary>
   public IReadOnlyList<OperationCurveSeries> Series { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(HasData)); RaisePropertyChanged(nameof(EmptyMessage)); } } } = Array.Empty<OperationCurveSeries>();
   /// <summary>
   /// 当前测量是否完成。
   /// </summary>
   public bool IsMeasurementComplete { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(EmptyMessage)); } }
   /// <summary>
   /// 没有内容时显示的提示。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string EmptyMessage => IsMeasurementComplete ? BarChip.Language.LangService.Instance.GetValue("UiNoChartDataReturnedCheckTheActionSData") : BarChip.Language.LangService.Instance.GetValue("UiWaitingForData");
   /// <summary>
   /// 是否具有运行数据。
   /// </summary>
   public bool HasData => Series.Any(s => s.X.Length > 0 && s.X.Length == s.Y.Length);
   /// <summary>
   /// 复制当前选中项的数据。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public OperationChartViewModel Copy() => new(Key, Title, Subtitle, XLabel, YLabel)
   { Series = Series, PlotTypes = PlotTypes, PlotConfigId = PlotConfigId, ActionId = ActionId, NodeId = NodeId, ScanNumber = ScanNumber,
     ComparisonEnabled = ComparisonEnabled, ComparisonName = ComparisonName, IsMeasurementComplete = IsMeasurementComplete, ConfigurationSnapshot = ConfigurationSnapshot?.Snapshot(), HistoricalConfiguration = HistoricalConfiguration?.Snapshot() };

}

public sealed class OperationStationViewModel : BarChip.Share.Localization.LocalizedBindableBase
{
   private readonly OperationViewModel _owner;
   /// <summary>
   /// 初始化 OperationStationViewModel 实例。
   /// </summary>
   /// <param name="model">型号或编辑模型。</param>
   /// <param name="owner">所属对象。</param>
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

   /// <summary>
   /// 曲线类型配置。
   /// </summary>
   public PlotTypeConfigurationService PlotTypes => _owner.GetPlotTypes(Id);
   /// <summary>
   /// 型号或编辑模型。
   /// </summary>
   public StationCondition Model { get; }
   /// <summary>
   /// 温度条件。
   /// </summary>
   public StationTemperatureViewModel Temperature { get; }
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id => Model.Id;
   /// <summary>
   /// 名称。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string Name => string.IsNullOrWhiteSpace(Model.Info?.Description) ? BarChip.Language.LangService.Instance.Format("UiStation0", Model.Info?.Index + 1) : Model.Info.Description;
   /// <summary>
   /// 数值或序号。
   /// </summary>
   public string Number => $"{Model.Info?.Index + 1:00}";
   /// <summary>
   /// 设备集合。
   /// </summary>
   public string Devices { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 运行状态。
   /// </summary>
   public OperationState State
   {
      get;
      internal set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(StatusText)); RaisePropertyChanged(nameof(IsBusy)); RefreshCommands();
      }
   }
   /// <summary>
   /// 状态说明文本。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string StatusText => State switch
   {
      OperationState.Running => BarChip.Language.LangService.Instance.GetValue("UiTesting"), OperationState.Paused => BarChip.Language.LangService.Instance.GetValue("UiPaused"), OperationState.Stopping => BarChip.Language.LangService.Instance.GetValue("UiStopping"),
      OperationState.Completed => BarChip.Language.LangService.Instance.GetValue("UiCompleted2"), OperationState.Interrupted => BarChip.Language.LangService.Instance.GetValue("UiInterrupted"), OperationState.Failed => BarChip.Language.LangService.Instance.GetValue("UiFault"),
      OperationState.Queued => BarChip.Language.LangService.Instance.GetValue("UiWaiting"), _ => BarChip.Language.LangService.Instance.GetValue("UiIdle")
   };
   /// <summary>
   /// 是否正在执行操作。
   /// </summary>
   public bool IsBusy => State is OperationState.Running or OperationState.Paused or OperationState.Stopping or OperationState.Queued;
   /// <summary>
   /// 当前执行步骤。
   /// </summary>
   public string CurrentStep { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// Bar 记录文本。
   /// </summary>
   public string BarText { get; internal set => SetProperty(ref field, value); } = "—";
   /// <summary>
   /// 芯片编号。
   /// </summary>
   public int ChipNumber { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Progress)); } }
   /// <summary>
   /// 芯片数量。
   /// </summary>
   public int ChipCount { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Progress)); } }
   /// <summary>
   /// 执行进度。
   /// </summary>
   public double Progress => ChipCount == 0 ? 0 : (double)ChipNumber / ChipCount * 100;
   /// <summary>
   /// 待处理内容数量。
   /// </summary>
   public int PendingCount { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 待执行测试的 Bar 集合。
   /// </summary>
   public string PendingBars { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 测试记录数量。
   /// </summary>
   public int RecordCount { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 良率。
   /// </summary>
   public string Yield { get; internal set => SetProperty(ref field, value); } = "—";
   /// <summary>
   /// 是否固定显示当前工位。
   /// </summary>
   public bool IsPinned { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 图表集合。
   /// </summary>
   public ObservableCollection<OperationChartViewModel> Charts { get; } = new();
   /// <summary>
   /// 起始值命令。
   /// </summary>
   public IAsyncRelayCommand StartCommand { get; }
   /// <summary>
   /// 复测操作命令。
   /// </summary>
   public IAsyncRelayCommand RetestCommand { get; }
   /// <summary>
   /// 暂停命令。
   /// </summary>
   public IRelayCommand PauseCommand { get; }
   /// <summary>
   /// 恢复运行命令。
   /// </summary>
   public IRelayCommand ResumeCommand { get; }
   /// <summary>
   /// 停止运行命令。
   /// </summary>
   public IRelayCommand StopCommand { get; }
   /// <summary>
   /// 刷新命令可执行状态。
   /// </summary>
   public void RefreshCommands()
   {
      StartCommand.NotifyCanExecuteChanged(); RetestCommand.NotifyCanExecuteChanged(); PauseCommand.NotifyCanExecuteChanged();
      ResumeCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 同步配置与当前来源的有效状态。
   /// </summary>
   public void Synchronize()
   {
      Temperature.Synchronize(Model.TemperatureCondition ??= new());
      RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(Number));
      var definitions = OperationChartInstances.Create(Model, PlotTypes.GetAll(), PlotTypes.ActionCatalog, PlotTypes);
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

/// <summary>
/// 初始化 OperationBarStage 实例。
/// </summary>
/// <param name="stationId">工位的稳定标识。</param>
/// <param name="name">名称。</param>
public sealed class OperationBarStage(Guid stationId, string name) : BarChip.Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 工位的稳定标识。
   /// </summary>
   public Guid StationId { get; } = stationId;
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; } = name;
   /// <summary>
   /// 已完成测试的芯片数量。
   /// </summary>
   public int CompletedChips { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 运行状态。
   /// </summary>
   public OperationState State { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(StatusText)); } }
   /// <summary>
   /// 结束节点是否执行完成。
   /// </summary>
   public bool EndCompleted { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 状态说明文本。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string StatusText => State switch
   {
      OperationState.Running => BarChip.Language.LangService.Instance.GetValue("UiTesting"), OperationState.Paused => BarChip.Language.LangService.Instance.GetValue("UiPaused"), OperationState.Stopping => BarChip.Language.LangService.Instance.GetValue("UiStopping"),
      OperationState.Completed => BarChip.Language.LangService.Instance.GetValue("UiCompleted2"), OperationState.Interrupted => BarChip.Language.LangService.Instance.GetValue("UiInterrupted"), OperationState.Failed => BarChip.Language.LangService.Instance.GetValue("UiFault"),
      OperationState.Queued => BarChip.Language.LangService.Instance.GetValue("UiWaiting"), _ => BarChip.Language.LangService.Instance.GetValue("UiPending")
   };
}

/// <summary>
/// 初始化 OperationChipViewModel 实例。
/// </summary>
/// <param name="number">数值或序号。</param>
public sealed class OperationChipViewModel(int number) : BarChip.Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 数值或序号。
   /// </summary>
   public int Number { get; } = number;
   /// <summary>
   /// 显示标签。
   /// </summary>
   public string Label => Number.ToString("00");
   /// <summary>
   /// 测试判定。
   /// </summary>
   public string Verdict { get; internal set => SetProperty(ref field, value); } = BarChip.Language.LangService.Instance.GetValue("UiPending");
   /// <summary>
   /// 测试记录集合。
   /// </summary>
   public Dictionary<Guid, OperationResultRow> Records { get; } = new();
}

/// <summary>
/// 初始化 OperationBarViewModel 实例。
/// </summary>
/// <param name="slot">料盒槽位。</param>
/// <param name="chipCount">芯片数量。</param>
/// <param name="box">料盒配置。</param>
public sealed class OperationBarViewModel(int slot, int chipCount, string box) : BarChip.Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id { get; } = Guid.NewGuid();
   /// <summary>
   /// 料盒配置。
   /// </summary>
   public string Box { get; } = box;
   /// <summary>
   /// 料盒槽位号。
   /// </summary>
   public int SlotNumber { get; } = slot;
   /// <summary>
   /// 槽位显示名称。
   /// </summary>
   public string SlotLabel => SlotNumber.ToString("00");
   /// <summary>
   /// 芯片数量。
   /// </summary>
   public int ChipCount { get; } = chipCount;
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set => SetProperty(ref field, value); } = $"B{slot:000}";
   /// <summary>
   /// 是否选中。
   /// </summary>
   public bool IsSelected { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 是否页面已加载状态。
   /// </summary>
   public bool IsLoaded { get; set => SetProperty(ref field, value); } = true;
   /// <summary>
   /// 当前显示工位的标识。
   /// </summary>
   public Guid? DisplayStationId { get; internal set; }
   /// <summary>
   /// 执行或显示模式。
   /// </summary>
   public OperationMode Mode { get; internal set; }
   /// <summary>
   /// 运行状态。
   /// </summary>
   public OperationState State { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
   /// <summary>
   /// 运行是否已开始。
   /// </summary>
   public bool HasStarted => Stages.Any(s => s.State is not (OperationState.Idle or OperationState.Queued));
   /// <summary>
   /// 是否允许选择。
   /// </summary>
   public bool CanSelect => IsLoaded && Stages.All(s => s.State is not
      (OperationState.Queued or OperationState.Running or OperationState.Paused or OperationState.Stopping));
   /// <summary>
   /// 状态说明文本。
   /// </summary>
   public string StatusText { get; internal set => SetProperty(ref field, value); } = BarChip.Language.LangService.Instance.GetValue("UiPending");
   /// <summary>
   /// 执行进度。
   /// </summary>
   public double Progress { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 工位测试阶段集合。
   /// </summary>
   public ObservableCollection<OperationBarStage> Stages { get; } = new();
   /// <summary>
   /// 芯片记录集合。
   /// </summary>
   public ObservableCollection<OperationChipViewModel> Chips { get; } = new(Enumerable.Range(1, chipCount).Select(n => new OperationChipViewModel(n)));
   /// <summary>
   /// 已完成测试的芯片数量。
   /// </summary>
   public int CompletedChips => Chips.Count(c => c.Verdict is "OK" or "NG" or "未判定");
   /// <summary>
   /// 合格芯片数量。
   /// </summary>
   public int OkChips => Chips.Count(c => c.Verdict == "OK");
   /// <summary>
   /// 不合格芯片数量。
   /// </summary>
   public int NgChips => Chips.Count(c => c.Verdict == "NG");
   /// <summary>
   /// 芯片测量结果摘要。
   /// </summary>
   public string ChipSummary => $"OK {OkChips} · NG {NgChips} · {CompletedChips}/{ChipCount}";
   /// <summary>
   /// 刷新汇总数量。
   /// </summary>
   internal void RefreshTotals()
   {
      var stage = Mode == OperationMode.Independent ? Stages.FirstOrDefault(s => s.StationId == DisplayStationId) : null;
      foreach (var chip in Chips)
      {
         if (Mode == OperationMode.Independent)
            chip.Verdict = DisplayStationId is { } id && chip.Records.TryGetValue(id, out var record) ? record.Verdict : BarChip.Language.LangService.Instance.GetValue("UiPending");
         else if (Stages.Count == 0 || Stages.Any(s => !chip.Records.ContainsKey(s.StationId)))
            chip.Verdict = chip.Records.Count > 0 ? BarChip.Language.LangService.Instance.GetValue("UiPartiallyCompleted") : BarChip.Language.LangService.Instance.GetValue("UiPending");
         else chip.Verdict = chip.Records.Values.Any(r => r.Verdict == "NG") ? "NG"
            : chip.Records.Values.All(r => r.Verdict == "OK") ? "OK" : "未判定";
      }
      if (Mode == OperationMode.Independent)
      {
         State = stage?.State ?? OperationState.Idle;
         StatusText = stage?.StatusText ?? BarChip.Language.LangService.Instance.GetValue("UiPending");
         Progress = 100d * (stage?.CompletedChips ?? 0) / ChipCount;
      }
      else
      {
         State = new[] { OperationState.Stopping, OperationState.Running, OperationState.Paused, OperationState.Queued,
            OperationState.Failed, OperationState.Interrupted }.FirstOrDefault(state => Stages.Any(s => s.State == state));
         if (State == OperationState.Idle && Stages.Count > 0 && Stages.All(s => s.State == OperationState.Completed)) State = OperationState.Completed;
         var active = Stages.FirstOrDefault(s => s.State == State);
         StatusText = State == OperationState.Completed ? BarChip.Language.LangService.Instance.GetValue("UiAllStationsCompleted") : active is null ? BarChip.Language.LangService.Instance.GetValue("UiPending")
            : State == OperationState.Running ? $"{active.Name} · {Stages.IndexOf(active) + 1}/{Stages.Count}" : active.StatusText;
         Progress = Stages.Count == 0 ? 0 : 100d * Stages.Sum(s => s.CompletedChips) / (Stages.Count * ChipCount);
      }
      RaisePropertyChanged(nameof(CanSelect));
      RaisePropertyChanged(nameof(CompletedChips)); RaisePropertyChanged(nameof(OkChips));
      RaisePropertyChanged(nameof(NgChips)); RaisePropertyChanged(nameof(ChipSummary));
   }
}

/// <summary>
/// 生产页展示和导出使用的测量结果行。
/// </summary>
/// <param name="Time">当前记录的时间。</param>
/// <param name="StationId">工位的稳定标识。</param>
/// <param name="StationName">工位名称。</param>
/// <param name="Bar">Bar 记录。</param>
/// <param name="ChipNumber">芯片编号。</param>
/// <param name="Mode">执行或显示模式。</param>
/// <param name="Product">产品信息。</param>
/// <param name="Batch">生产批次。</param>
/// <param name="Wafer">晶圆信息。</param>
/// <param name="Measurement">测量结果。</param>
/// <param name="Charts">图表集合。</param>
public sealed record OperationResultRow(DateTimeOffset Time, Guid StationId, string StationName,
   OperationBarViewModel Bar, int ChipNumber, OperationMode Mode, string Product, string Batch, string Wafer,
   OperationChipMeasurement Measurement, IReadOnlyList<OperationChartViewModel> Charts)
{
   /// <summary>
   /// Bar 名称。
   /// </summary>
   public string BarName { get; } = Bar.Name;
   /// <summary>
   /// 料盒槽位。
   /// </summary>
   public string Slot => $"{Bar.Box} / {Bar.SlotLabel}";
   /// <summary>
   /// 测试判定。
   /// </summary>
   public string Verdict => Measurement.Passed is true ? "OK" : Measurement.Passed is false ? "NG" : "未判定";
   /// <summary>
   /// 功率。
   /// </summary>
   public string Power => Measurement.Power?.ToString("F3") ?? "—";
   /// <summary>
   /// 电压。
   /// </summary>
   public string Voltage => Measurement.Voltage?.ToString("F3") ?? "—";
   /// <summary>
   /// 波长。
   /// </summary>
   public string Wavelength => Measurement.Wavelength?.ToString("F2") ?? "—";
   /// <summary>
   /// 参数分档结果集合。
   /// </summary>
   public IReadOnlyList<GradeResultPresentation> GradeResults { get; } = Measurement.Grades.Select(g => new GradeResultPresentation(g)).ToArray();
   /// <summary>
   /// 参数分档结果摘要。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string GradeSummary => GradeResults.Count == 0 ? "—" : string.Join(" · ",
      GradeResults.GroupBy(g => g.Result.Status).Select(group => group.Key switch
      {
         GradeMatchStatus.Matched => BarChip.Language.LangService.Instance.Format("Ui0BinnedItems", group.Count()),
         GradeMatchStatus.NG => BarChip.Language.LangService.Instance.Format("Ui0NGItems", group.Count()),
         GradeMatchStatus.Conflict => BarChip.Language.LangService.Instance.Format("Ui0Conflicts", group.Count()),
         _ => BarChip.Language.LangService.Instance.Format("Ui0InvalidItems", group.Count())
      }));
}

/// <summary>
/// 生产结果筛选项。
/// </summary>
/// <param name="Key">用于查找或绑定的键。</param>
/// <param name="Name">名称。</param>
public sealed record OperationFilter(string Key, string Name);
/// <summary>
/// 生产运行日志。
/// </summary>
/// <param name="Time">当前记录的时间。</param>
/// <param name="Station">工位。</param>
/// <param name="Message">提示或日志消息。</param>
public sealed record OperationLog(DateTimeOffset Time, string Station, string Message);
public enum MagazineSelectionMode { Replace, Add, Remove, Toggle, Browse }
/// <summary>
/// 料盒槽位选择操作及其范围。
/// </summary>
/// <param name="Bars">Bar 记录集合。</param>
/// <param name="Mode">执行或显示模式。</param>
public sealed record MagazineSelection(IReadOnlyList<OperationBarViewModel> Bars, MagazineSelectionMode Mode);
