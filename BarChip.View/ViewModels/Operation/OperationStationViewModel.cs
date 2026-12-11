using BarChip.Common.Serialization;
using BarChip.Flow.Metadata;
using BarChip.View.Services.Operation;
using BarChip.View.Services.Plots;
using System.Collections.ObjectModel;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using CommunityToolkit.Mvvm.Input;
using BarChip.Flow.Operation;
using BarChip.Flow.Runtime;
using BarChip.Flow.Configuration;
using System.Globalization;

namespace BarChip.View.ViewModels.Operation;

public sealed class ManualDebugNodeSelection(Guid nodeId, string name, string preferenceKey,
   bool deferredAfterBar, bool isSelected, Action<bool> selectionChanged) : Share.Localization.LocalizedBindableBase
{
   public Guid NodeId { get; } = nodeId;
   public string Name { get; } = name;
   public string PreferenceKey { get; } = preferenceKey;
   public bool DeferredAfterBar { get; } = deferredAfterBar;
   public bool IsSelected { get; set { if (SetProperty(ref field, value)) selectionChanged(value); } } = isSelected;
}

public sealed partial class OperationStationViewModel : Share.Localization.LocalizedBindableBase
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
      ManualStartCommand = new AsyncRelayCommand(() => owner.StartManualStationAsync(this), () => owner.CanStartManualStation(this));
      PauseResumeCommand = new RelayCommand(() => owner.ToggleStationPauseResume(this), () => owner.CanToggleStationPauseResume(this));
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
   [Language.LocalizedProperty] public string Name => string.IsNullOrWhiteSpace(Model.Info?.Description) ? Language.LangService.Instance.Format("UiStation0", Model.Info?.Index + 1) : Model.Info.Description;
   /// <summary>工位卡片和所属图表共用的名称标签颜色。</summary>
   public string LabelColor => Model.Info?.LabelColor ?? Models.StationLabelColors.ForIndex(0);
   /// <summary>
   /// 数值或序号。
   /// </summary>
   public string Number => $"{Model.Info?.Index + 1:00}";
   public static IReadOnlyList<KeyValuePair<ManualTestMode, string>> ManualTestModes { get; } =
   [
      new(ManualTestMode.WholeBar, Language.LangService.Instance.GetValue("UiWholeBar")),
      new(ManualTestMode.SingleChip, Language.LangService.Instance.GetValue("UiSingleChip"))
   ];
   public ManualTestMode ManualMode
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(IsSingleChipMode));
         RaisePropertyChanged(nameof(ManualChipNoError));
         SynchronizeManualDebugNodes(resetDeferredDefaults: true);
      }
   }
   public bool IsSingleChipMode => ManualMode == ManualTestMode.SingleChip;
   public ObservableCollection<ManualDebugNodeSelection> ManualDebugNodes { get; } = [];
   public bool IsManualDebugMenuOpen { get; set => SetProperty(ref field, value); }
   [RelayCommand]
   private void ToggleManualDebugMenu() => IsManualDebugMenuOpen = !IsManualDebugMenuOpen;
   [Language.LocalizedProperty]
   public string ManualDebugSelectionSummary
   {
      get
      {
         var selected = ManualDebugNodes.Count(node => node.IsSelected);
         return selected == ManualDebugNodes.Count && selected > 0
            ? Language.LangService.Instance.GetValue("UiAllItems")
            : Language.LangService.Instance.Format("UiDebugItemCount0Of1", selected, ManualDebugNodes.Count);
      }
   }
   public string ManualBarNo
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(ManualBarNoError));
      }
   } = "";
   public string ManualChipNumber
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(ManualChipNoError));
      }
   } = "1";
   [Language.LocalizedProperty] public string? ManualBarNoError => string.IsNullOrWhiteSpace(ManualBarNo)
      ? Language.LangService.Instance.GetValue("UiManualBarNoRequired") : null;
   [Language.LocalizedProperty] public string? ManualChipNoError
   {
      get
      {
         if (!IsSingleChipMode) return null;
         return !int.TryParse(ManualChipNumber, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number < 1 || number > _owner.ManualChipCount
            ? Language.LangService.Instance.Format("UiChipInvalidNumber", _owner.ManualChipCount) : null;
      }
   }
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
   [Language.LocalizedProperty] public string StatusText => State switch
   {
      OperationState.EndedEarly => "提前结束",
      OperationState.Running => Language.LangService.Instance.GetValue("UiTesting"), OperationState.Paused => Language.LangService.Instance.GetValue("UiPaused"), OperationState.Stopping => Language.LangService.Instance.GetValue("UiStopping"),
      OperationState.Completed => Language.LangService.Instance.GetValue("UiCompleted2"), OperationState.Interrupted => Language.LangService.Instance.GetValue("UiInterrupted"), OperationState.Failed => Language.LangService.Instance.GetValue("UiFault"),
      OperationState.Queued => Language.LangService.Instance.GetValue("UiWaiting"), _ => Language.LangService.Instance.GetValue("UiIdle")
   };
   /// <summary>
   /// 是否正在执行操作。
   /// </summary>
   public bool IsBusy => State is OperationState.Running or OperationState.Paused or OperationState.Stopping or OperationState.Queued;
   /// <summary>
   /// 当前执行步骤。
   /// </summary>
   public string CurrentStep { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>当前运行最后完成的 Chip，用于区分实时采集和已提交结果。</summary>
   internal int LastCompletedChipNumber { get; set; }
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
   /// <summary>同一节点的扫描、点位共用一个绘图区；各工位独立维护选择和跟随。</summary>
   public ObservableCollection<OperationChartGroupViewModel> ChartGroups { get; } = new();
   public OperationChartLaneViewModel OtherCharts { get; } = new();
   public OperationChartLaneViewModel SpectrumCharts { get; } = new();
   /// <summary>当前预览的实物 Bar 身份，与 Chip 编号共同防止详情显示其它对象的曲线。</summary>
   internal Guid PreviewBarId { get; set; }
   public int PreviewChipNumber { get; private set => SetProperty(ref field, value); }

   internal void ResetChartPreview()
   {
      PreviewChipNumber = 0;
      foreach (var chart in Charts)
      {
         chart.Series = Array.Empty<OperationCurveSeries>();
         chart.AcquisitionState = OperationChartState.Pending;
         chart.AcquisitionOrder = 0;
         chart.AcquisitionError = "";
         chart.IsMeasurementComplete = false;
         chart.ResetViewport();
      }
      foreach (var group in ChartGroups) group.BeginChip();
   }

   /// <summary>只接收本工位当前 Chip 的快照，完成记录不能覆盖已开始的下一颗。</summary>
   internal void ApplyChartPreview(OperationCurveUpdate update, bool completed = false)
   {
      if (update.ChipNumber < PreviewChipNumber) return;
      if (update.ChipNumber != PreviewChipNumber)
      {
         ResetChartPreview();
         PreviewChipNumber = update.ChipNumber;
      }
      foreach (var chart in Charts)
      {
         chart.Series = update.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>();
         var progress = update.ChartProgress.GetValueOrDefault(chart.Key);
         chart.AcquisitionOrder = progress?.Order ?? 0;
         chart.AcquisitionError = progress?.Error ?? "";
         chart.AcquisitionState = progress?.State ?? (completed ? OperationChartState.Skipped : OperationChartState.Pending);
         chart.IsMeasurementComplete = chart.AcquisitionState is not (OperationChartState.Pending or OperationChartState.Acquiring);
      }
      foreach (var group in ChartGroups) group.UpdateAcquisition();
   }

   internal void CompleteChartPreview(OperationChipMeasurement measurement)
   {
      if (measurement.ChipNumber < PreviewChipNumber) return;
      var progress = Charts.ToDictionary(c => c.Key, c => measurement.ChartProgress.GetValueOrDefault(c.Key)
         ?? new OperationChartProgress(measurement.Curves.ContainsKey(c.Key)
            ? OperationChartState.Completed : OperationChartState.Skipped, 0));
      ApplyChartPreview(new(measurement.ChipNumber, measurement.Curves) { ChartProgress = progress });
   }

   internal void SetChartConfigurationSnapshot(bool capture)
   {
      foreach (var chart in Charts) chart.HistoricalConfiguration = capture ? chart.ConfigurationSnapshot?.Snapshot() : null;
      foreach (var group in ChartGroups) group.SyncOverlapAppearance();
   }

   /// <summary>
   /// 在非实时运行阶段按当轮缓存显示指定 Bar/Chip 的全部曲线；无记录时清空图表而不保留上一颗数据。
   /// </summary>
   internal void DisplayChipSnapshot(OperationChipCurveSnapshot? snapshot, Guid barId, int chipNumber)
   {
      PreviewBarId = barId;
      PreviewChipNumber = chipNumber;
      if (snapshot is null)
      {
         foreach (var chart in Charts)
         {
            chart.HistoricalConfiguration = null;
            chart.Series = Array.Empty<OperationCurveSeries>();
            chart.AcquisitionState = OperationChartState.Pending;
            chart.AcquisitionOrder = 0;
            chart.AcquisitionError = "";
            chart.IsMeasurementComplete = false;
            chart.ResetViewport();
         }
      }
      else
      {
         foreach (var chart in Charts)
         {
            chart.HistoricalConfiguration = snapshot.PlotConfigurations?.GetValueOrDefault(chart.PlotConfigId)?.Snapshot();
            chart.Series = snapshot.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>();
            var progress = snapshot.ChartProgress.GetValueOrDefault(chart.Key);
            chart.AcquisitionOrder = progress?.Order ?? 0;
            chart.AcquisitionError = progress?.Error ?? "";
            chart.AcquisitionState = progress?.State ?? (snapshot.Curves.ContainsKey(chart.Key)
               ? OperationChartState.Completed : OperationChartState.Skipped);
            chart.IsMeasurementComplete = chart.AcquisitionState is not (OperationChartState.Pending or OperationChartState.Acquiring);
            chart.ResetViewport();
         }
      }

      foreach (var group in ChartGroups)
      {
         group.SyncOverlapAppearance();
         group.RefreshDisplayedChip(preserveSelection: true);
      }
   }
   /// <summary>
   /// 起始值命令。
   /// </summary>
   public IAsyncRelayCommand StartCommand { get; }
   public IAsyncRelayCommand ManualStartCommand { get; }
   /// <summary>根据工位状态暂停或继续手动运行。</summary>
   public IRelayCommand PauseResumeCommand { get; }
   /// <summary>
   /// 停止运行命令。
   /// </summary>
   public IRelayCommand StopCommand { get; }
   /// <summary>
   /// 刷新命令可执行状态。
   /// </summary>
   public void RefreshCommands()
   {
      StartCommand.NotifyCanExecuteChanged(); ManualStartCommand.NotifyCanExecuteChanged();
      PauseResumeCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 同步配置与当前来源的有效状态。
   /// </summary>
   public void Synchronize()
   {
      Temperature.Synchronize(Model.TemperatureCondition ??= new(), Model.TemperatureDisplaySettings ??= new());
      RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(Number));
      RaisePropertyChanged(nameof(LabelColor));
      SynchronizeManualDebugNodes();
      var definitions = OperationChartInstances.Create(Model, PlotTypes.GetAll(), PlotTypes.ActionCatalog, PlotTypes);
      var previous = Charts.ToDictionary(c => c.Key);
      var previousGroups = ChartGroups.ToDictionary(g => (g.NodeId, g.PlotConfigId));
      var nextCharts = new List<OperationChartViewModel>();
      foreach (var chart in definitions)
      {
         if (previous.TryGetValue(chart.Key, out var existing))
         {
            if (existing.Title == chart.Title && existing.StationName == chart.StationName && existing.Subtitle == chart.Subtitle
                && existing.IsSpectrum == chart.IsSpectrum && existing.PointPosition == chart.PointPosition
                && existing.PointName == chart.PointName && existing.NodeName == chart.NodeName
                && existing.XLabel == chart.XLabel && existing.YLabel == chart.YLabel)
            {
               existing.PlotConfigId = chart.PlotConfigId;
               existing.ConfigurationSnapshot = chart.ConfigurationSnapshot;
               existing.ComparisonEnabled = chart.ComparisonEnabled;
               existing.ComparisonName = chart.ComparisonName;
               existing.StationLabelColor = chart.StationLabelColor;
               nextCharts.Add(existing);
               continue;
            }
            chart.Series = existing.Series;
            chart.IsMeasurementComplete = existing.IsMeasurementComplete;
            chart.AcquisitionState = existing.AcquisitionState;
            chart.AcquisitionOrder = existing.AcquisitionOrder;
            chart.AcquisitionError = existing.AcquisitionError;
         }
         nextCharts.Add(chart);
      }
      ReplaceIfChanged(Charts, nextCharts);
      var nextGroups = new List<OperationChartGroupViewModel>();
      foreach (var group in Charts.GroupBy(c => (c.NodeId, c.PlotConfigId)))
      {
         var instances = group.ToArray();
         // 配置无变化时保留组对象，刷新界面不会重置用户正在查看的测量点。
         if (previousGroups.TryGetValue(group.Key, out var existing) && existing.Charts.SequenceEqual(instances))
            nextGroups.Add(existing);
         else
            nextGroups.Add(new(instances, chart => _owner.ExpandChartCommand.Execute(chart)));
      }
      ReplaceIfChanged(ChartGroups, nextGroups);
      foreach (var group in ChartGroups) group.SyncOverlapAppearance();
      OtherCharts.UpdateGroups(nextGroups.Where(group => !group.IsSpectrum).ToArray());
      SpectrumCharts.UpdateGroups(nextGroups.Where(group => group.IsSpectrum).ToArray());
   }

   internal FlowExecutionFilter CreateManualExecutionFilter()
   {
      var selected = ManualDebugNodes.Where(node => node.IsSelected).Select(node => node.NodeId).ToHashSet();
      var excluded = new HashSet<Guid>();
      var configuration = Model.FlowConfiguration;
      if (configuration is null) return new(excluded);

      foreach (var node in configuration.Nodes.Where(node => node.IsEnabled()
          && node.Kind is not (FlowNodeKind.Start or FlowNodeKind.End)))
      {
         var behavior = PlotTypes.ActionCatalog.Find(node.GetActionId())?.Metadata.ManualDebugBehavior;
         if (behavior == FlowEngine.ManualDebugBehavior.Skip
             || behavior == FlowEngine.ManualDebugBehavior.Selectable && !selected.Contains(node.Id))
            excluded.Add(node.Id);
      }
      return new(excluded);
   }

   private void SynchronizeManualDebugNodes(bool resetDeferredDefaults = false)
   {
      var previous = ManualDebugNodes.ToDictionary(node => node.NodeId);
      var catalog = PlotTypes.ActionCatalog;
      var next = Model.FlowConfiguration?.Nodes
         .Where(node => node.Kind == FlowNodeKind.Action && node.IsEnabled())
         .Select(node => (Node: node, Metadata: catalog.Find(node.GetActionId())?.Metadata))
         .Where(item => item.Metadata?.ManualDebugBehavior == FlowEngine.ManualDebugBehavior.Selectable)
         .Select(item =>
         {
            var deferred = item.Metadata!.DeferredAfterBar;
            var preferenceKey = GetManualDebugPreferenceKey(item.Node);
            var hasSavedSelection = _owner.TryGetManualDebugSelection(preferenceKey, out var savedSelection);
            var hasPreviousSelection = previous.TryGetValue(item.Node.Id, out var existing)
               && string.Equals(existing.PreferenceKey, preferenceKey, StringComparison.Ordinal);
            var selected = hasSavedSelection
               ? savedSelection
               : resetDeferredDefaults && deferred
                  ? ManualMode != ManualTestMode.SingleChip
                  : hasPreviousSelection
                     ? existing!.IsSelected
                     : ManualMode != ManualTestMode.SingleChip || !deferred;
            return new ManualDebugNodeSelection(item.Node.Id, item.Node.Name, preferenceKey, deferred, selected,
               isSelected =>
               {
                  RaisePropertyChanged(nameof(ManualDebugSelectionSummary));
                  _owner.SaveManualDebugSelection(preferenceKey, isSelected);
               });
         }).ToArray() ?? [];

      ManualDebugNodes.Clear();
      foreach (var item in next) ManualDebugNodes.Add(item);
      RaisePropertyChanged(nameof(ManualDebugSelectionSummary));
   }

   private static string GetManualDebugPreferenceKey(FlowNode node)
      => $"{node.GetActionId().Trim().ToUpperInvariant()}|{node.Name.Trim().ToUpperInvariant()}";
   /// <summary>参数回写但图表身份未变化时，不清空集合，避免单元调试触发整组控件卸载重建。</summary>
   private static void ReplaceIfChanged<T>(ObservableCollection<T> target, IReadOnlyList<T> next)
   {
      if (target.SequenceEqual(next)) return;
      target.Clear();
      foreach (var item in next) target.Add(item);
   }
}
