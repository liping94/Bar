using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BarChip.PermissionControl;
using BarChip.Flow;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Services;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Prism.Regions;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel : BindableBase, INavigationAware
{
   public PlotTypeConfigurationService PlotTypes=>_context.PlotTypes;
   internal Dispatcher UiDispatcher => _dispatcher;
   private readonly AppContext _context;
   private readonly IOperationExecutionFactory _execution;
   private readonly HardwareService _hardware;
   private readonly SessionProductionStatistics _productionStatistics = new();
   private readonly List<OperationResultRow> _records = new();
   private ObservableCollection<StationCondition>? _source;
   private readonly Dictionary<Guid, INotifyCollectionChanged> _spectralSources = new();
   private bool _initialized;
   private bool _configurationPending;
   private int _boxSequence;
   private Task? _initialization;
   private bool _active = true;
   private int _loadVersion;
   private bool _savingSettings;
   private bool _switchingModel;
   private bool _isDockExpanded = true;
   private bool _isDockMaximized;
   private GridLength _dockHeight = new(210);
   private GridLength _expandedDockHeight = new(210);
   private readonly HashSet<HardwareRuntime> _deviceStates = new();

   public OperationViewModel(AppContext context, IOperationExecutionFactory execution, HardwareService hardware)
   {
      _context = context; _execution = execution; _hardware = hardware;
      PropertyChangedEventManager.AddHandler(AccountInfo.Instance, OnAccountChanged, nameof(AccountInfo.User));
      WeakEventManager<PlotTypeConfigurationService, PlotTypeChangedEventArgs>.AddHandler(context.PlotTypes,
         nameof(context.PlotTypes.Changed), (_, _) =>
         {
            if (_dispatcher.CheckAccess()) OnPlotTypesChanged();
            else _dispatcher.BeginInvoke(new Action(OnPlotTypesChanged));
         });
      WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context,
         nameof(context.StationConfigurationChanged), (_, _) =>
         {
            if (_active && _initialized) SynchronizeStations(); else _configurationPending = true;
         });
      WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(context,
         nameof(context.ActiveModelChanged), (_, args) =>
         {
            if (_dispatcher.CheckAccess()) OnActiveModelChanged(args);
            else _dispatcher.BeginInvoke(new Action(() => OnActiveModelChanged(args)));
         });
      _dispatcher.ShutdownStarted += (_, _) =>
      {
         foreach (var job in _jobs.Values)
         {
            job.Cancellation.Cancel(); job.ResumeSignal?.TrySetResult(true);
            foreach (var runner in job.Runners.Values) runner.Control.Stop();
         }
      };
   }

   public OperationCollection<OperationStationViewModel> Stations { get; } = new();
   public OperationCollection<OperationBarViewModel> Bars { get; } = new();
   public ObservableCollection<OperationResultRow> Results { get; } = new();
   public ObservableCollection<OperationLog> Logs { get; } = new();
   public OperationCollection<OperationChartViewModel> Charts { get; } = new();
   public OperationCollection<OperationChartRow> ChartRows { get; } = new();
   public OperationCollection<OperationFilter> ResultStations { get; } = new();
   public OperationCollection<OperationFilter> ResultBars { get; } = new();
   public IReadOnlyList<OperationModeItem> Modes => OperationModes.All;
   public string[] Verdicts { get; } = { "全部", "OK", "NG", "未判定" };
   public string[] ComparisonKinds => PlotTypes.GetAll().Where(t => t.ComparisonEnabled && t.ActionIds.Length > 0).Select(t => t.ConfigId).ToArray();
   public IReadOnlyList<PlotChoice<string>> ComparisonChoices => PlotTypes.GetAll().Where(t => t.ComparisonEnabled && t.ActionIds.Length > 0)
      .Select(t => new PlotChoice<string>(t.ConfigId, t.Name)).ToArray();
   private void OnPlotTypesChanged()
   {
      if (IsBusy) { _configurationPending = true; return; }
      RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
      if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
      if (_active && _initialized) SynchronizeStations(); else _configurationPending = true;
   }
   public OperationCondition? Settings { get; private set => SetProperty(ref field, value); }
   public bool IsIndependent => Settings?.Mode == OperationMode.Independent;
   public bool IsBusy => _jobs.Count > 0;
   public bool CanEdit => !IsBusy && IsReady && !_savingSettings && !_switchingModel;
   public bool CanSelectBars => CanEdit;
   public bool IsReady => _initialized && !IsLoading && string.IsNullOrEmpty(LoadError);
   public bool IsLoading { get; private set => SetProperty(ref field, value); } = true;
   public string LoadError { get; private set => SetProperty(ref field, value); } = "";
   public string OperatorName => AccountInfo.Instance.User?.EffectiveDisplayName ?? "—";
   private void OnAccountChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (_dispatcher.CheckAccess()) RaisePropertyChanged(nameof(OperatorName));
      else _dispatcher.BeginInvoke(new Action(() => RaisePropertyChanged(nameof(OperatorName))));
   }
   public int BoxColumns { get; private set => SetProperty(ref field, value); } = 2;
   public int BoxRows { get; private set => SetProperty(ref field, value); } = 17;
   public bool IsSelecting { get; set => SetProperty(ref field, value); } = true;
   public bool IsDockExpanded
   {
      get => _isDockExpanded;
      set
      {
         if (_isDockExpanded == value) return;
         if (!value && !_isDockMaximized && !IsMagazineExpanded && DockHeight.IsAbsolute && DockHeight.Value > 38)
            _expandedDockHeight = DockHeight;
         if (!SetProperty(ref _isDockExpanded, value)) return;
         if (value && !_isDockMaximized && !IsMagazineExpanded) DockHeight = _expandedDockHeight;
         else if (!value) DockHeight = new GridLength(38);
      }
   }
   public bool IsDockMaximized { get => _isDockMaximized; private set => SetProperty(ref _isDockMaximized, value); }
   public GridLength DockHeight
   {
      get => _dockHeight;
      set
      {
         if (!SetProperty(ref _dockHeight, value)) return;
         if (value.IsAbsolute && value.Value > 38 && IsDockExpanded && !IsDockMaximized && !IsMagazineExpanded)
            _expandedDockHeight = value;
      }
   }
   public bool IsMagazineExpanded { get; private set => SetProperty(ref field, value); }
   public int DockTab { get; set => SetProperty(ref field, value); }
   public string SlotInput { get; set => SetProperty(ref field, value); } = "";
   public string Message { get; private set => SetProperty(ref field, value); } = "";
   public OperationStationViewModel? SelectedStation
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RefreshBarDisplay(); RefreshCharts(); NotifyState(); RaisePropertyChanged(nameof(DetailTitle));
      }
   }
   public OperationBarViewModel? SelectedBar
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         if (value is not null) { value.DisplayStationId = SelectedStation?.Id; value.RefreshTotals(); }
         SelectedChip = value?.Chips.FirstOrDefault();
         RefreshCharts(); RaisePropertyChanged(nameof(DetailTitle));
      }
   }
   public OperationChipViewModel? SelectedChip { get; set { if (SetProperty(ref field, value)) RefreshCharts(); } }
   public int DetailTab { get; set { if (SetProperty(ref field, value)) { RefreshCharts(); RaisePropertyChanged(nameof(DetailTitle)); } } }
   public string DetailTitle => DetailTab == 1 ? SelectedBar?.Name ?? "Bar" : DetailTab == 2 ? "曲线对比" : SelectedStation?.Name ?? "工位";
   public string ComparisonKind { get; set { if (SetProperty(ref field, value)) RefreshCharts(); } } = "";
   public OperationResultRow? SelectedResult
   {
      get;
      set
      {
         if (!SetProperty(ref field, value) || value is null) return;
         SelectedStation = Stations.FirstOrDefault(s => s.Id == value.StationId);
         SelectedBar = value.Bar; SelectedChip = value.Bar.Chips.First(c => c.Number == value.ChipNumber);
         DetailTab = 1; RefreshCharts();
      }
   }
   public string ResultStationKey { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "";
   public string ResultBarKey { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "";
   public string ResultChip { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "";
   public string ResultVerdict { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "全部";
   public string SelectionSummary => $"已选 {Bars.Count(b => b.IsSelected)} 根 · {Bars.Where(b => b.IsSelected).Sum(b => b.ChipCount)} Chip";
   public int CompletedBars => TodaySummary.CompletedBars;
   public int CompletedChips => TodaySummary.TotalChips;
   public int OkChips => TodaySummary.OkChips;
   public int NgChips => TodaySummary.NgChips;
   public string BarMetricTitle => "今日完成 Bar";
   public string ChipMetricTitle => "今日完成 Chip";
   public string YieldMetricTitle => "今日良率 ▾";
   public string YieldTitle => "设备生产良率";
   public string MagazineStatusScope => IsIndependent ? $"状态 · {SelectedStation?.Name ?? "—"}" : "";
   public bool HasYieldData => OkChips + NgChips > 0;
   public bool IsYieldOpen { get; set => SetProperty(ref field, value); }
   public string[] YieldChartModes { get; } = { "环形图", "柱状图" };
   public string YieldChartMode { get; set => SetProperty(ref field, value); } = "环形图";
   public string Yield => TodaySummary.Yield;
   public int RecordCount => _records.Count;
   public string ControlScope => IsIndependent ? "全部工位" : "整线流程";
   public string FlowSummary => IsIndependent
      ? $"公共范围 {Bars.Count(b => b.IsSelected)} 根 Bar · 本站待测 {SelectedStation?.PendingCount ?? 0} 根"
      : $"工位顺序 · {string.Join(" → ", Stations.Select(s => s.Name))}";
   public string StartHint => IsIndependent ? "各工位按公共 Bar 范围独立执行本站流程" : "所选 Bar 逐根按工位顺序完成全部流程";

   private void RefreshBarDisplay()
   {
      foreach (var bar in Bars.Concat(SelectedBar is { } selected ? new[] { selected } : Array.Empty<OperationBarViewModel>()).Distinct())
      { bar.DisplayStationId = SelectedStation?.Id; bar.RefreshTotals(); }
   }

   [RelayCommand]
   private void ToggleYield()
   {
      if (IsYieldOpen) return;
      RangeStart = DateTime.Today;
      RangeEnd = DateTime.Today.AddDays(1).AddSeconds(-1);
      IsYieldOpen = true;
      _ = QueryRangeSummaryAsync();
   }
   [RelayCommand] private void CloseYield() => IsYieldOpen = false;

   [RelayCommand]
   private Task LoadedAsync() => _initialization ??= InitializeAsync(_loadVersion);

   private async Task InitializeAsync(int version)
   {
      try
      {
         IsLoading = true; LoadError = "";
         await Dispatcher.Yield(DispatcherPriority.Background);
         await _context.InitParam;
         await PlotTypes.InitializeAsync();
         await RefreshTodaySummaryAsync();
         if (!_active || version != _loadVersion) return;
         OperationStartupMetrics.Mark("configuration-ready");
         Settings = _context.Condition!.OperationCondition ??= new();
         Settings.IsLocked = true;
         if (!_initialized)
         {
            var type = Settings.MagazineTypes.Single(t => t.Id == Settings.SelectedMagazineTypeId); var chips = Settings.ChipsPerBar;
            var mode = Settings.Mode; var box = $"{_boxSequence + 1:000}";
            var source = _context.Condition.StationConditions.ToArray();
            var prepared = await Task.Run(() => (Bars: PrepareMagazine(type, chips, mode, box),
               Stations: source.Select(s => new OperationStationViewModel(s, this)).ToArray()));
            if (!_active || version != _loadVersion) return;
            PropertyChangedEventManager.RemoveHandler(Settings, OnSettingsChanged, "");
            PropertyChangedEventManager.AddHandler(Settings, OnSettingsChanged, "");
            Stations.Replace(prepared.Stations);
            PublishMagazine(type, prepared.Bars);
            OperationStartupMetrics.Mark("stations-magazine-published");
         }
         if (!IsBusy) SynchronizeStations(_configurationPending);
         _initialized = true; IsLoading = false;
         RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
         if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
         RaisePropertyChanged(nameof(IsReady)); RaisePropertyChanged(nameof(OperatorName));
         NotifyState();
         OperationStartupMetrics.Mark("dashboard-ready");
         _ = LoadDevicesAsync(version);
      }
      catch (Exception ex)
      {
         if (!_active || version != _loadVersion) return;
         IsLoading = false; LoadError = $"加载失败：{ex.GetBaseException().Message}";
         RaisePropertyChanged(nameof(IsReady)); NotifyState();
      }
   }

   private async Task LoadDevicesAsync(int version)
   {
      try { await _hardware.InitializeAsync(); if (_active && version == _loadVersion) UpdateDevices(); }
      catch (Exception ex) { if (_active && version == _loadVersion) Message = $"设备目录：{ex.GetBaseException().Message}"; }
   }

   [RelayCommand]
   private async Task RetryAsync()
   {
      if (IsLoading) return;
      var version = ++_loadVersion;
      IsLoading = true; LoadError = "";
      try { await _context.RetryInitializationAsync(); } catch { /* InitializeAsync 统一展示错误。 */ }
      if (!_active || version != _loadVersion) return;
      _initialization = InitializeAsync(version);
      await _initialization;
   }
   private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
   {
      if (args.PropertyName != nameof(OperationCondition.Mode)) return;
      foreach (var bar in Bars)
      {
         if (!bar.HasStarted) { bar.Stages.Clear(); bar.Mode = Settings!.Mode; }
         else if (bar.Mode != Settings!.Mode) bar.IsSelected = false;
      }
      RefreshBarDisplay(); NotifyState(); RefreshCharts();
   }
   private void SynchronizeStations(bool refreshDefinitions = true)
   {
      if (IsBusy) { _configurationPending = true; return; }
      if (_context.Condition is null) return;
      _configurationPending = false;
      var source = _context.Condition.StationConditions;
      if (!ReferenceEquals(_source, source))
      {
         if (_source is not null) CollectionChangedEventManager.RemoveHandler(_source, StationsChanged);
         _source = source; CollectionChangedEventManager.AddHandler(source, StationsChanged);
      }
      foreach (var removed in Stations.Where(s => !source.Contains(s.Model)).ToArray())
      {
         removed.Temperature.Dispose();
         Stations.Remove(removed);
         if (_spectralSources.Remove(removed.Id, out var previous)) CollectionChangedEventManager.RemoveHandler(previous, SpectralChanged);
      }
      for (var i = 0; i < source.Count; i++)
      {
         var station = Stations.FirstOrDefault(s => ReferenceEquals(s.Model, source[i]));
         if (station is null) { station = new(source[i], this); Stations.Insert(i, station); }
         else
         {
            if (Stations.IndexOf(station) != i) Stations.Move(Stations.IndexOf(station), i);
            if (refreshDefinitions) station.Synchronize();
         }
         _spectralSources.TryGetValue(station.Id, out var old);
         if (station.Model.SpectralCondition?.ConditionItems is { } points && !ReferenceEquals(old, points))
         {
            if (old is not null) CollectionChangedEventManager.RemoveHandler(old, SpectralChanged);
            _spectralSources[station.Id] = points; CollectionChangedEventManager.AddHandler(points, SpectralChanged);
         }
      }
      if (SelectedStation is null || !Stations.Contains(SelectedStation)) SelectedStation = Stations.FirstOrDefault();
      var filter = ResultStationKey;
      ResultStations.Replace(new[] { new OperationFilter("", "全部工位") }
         .Concat(Stations.Select(s => new OperationFilter(s.Id.ToString(), s.Name)))
         .Concat(_records.DistinctBy(r => r.StationId).Where(r => Stations.All(s => s.Id != r.StationId))
            .Select(r => new OperationFilter(r.StationId.ToString(), r.StationName))));
      ResultStationKey = ResultStations.Any(s => s.Key == filter) ? filter : "";
      RaisePropertyChanged(nameof(DetailTitle));
      UpdateDevices(); NotifyState(); RefreshCharts();
   }
   private void StationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
   { if (_active) SynchronizeStations(); else _configurationPending = true; }

   /// <summary>按工位提交实测温度；无有效读数时传 null。不会修改温控设置或运行状态。</summary>
   public void UpdateStationTemperature(Guid stationId, double? temperature)
   {
      var condition = _context.Condition;
      void Apply()
      {
         if (ReferenceEquals(condition, _context.Condition))
            Stations.FirstOrDefault(station => station.Id == stationId)?.Temperature.UpdateReading(temperature);
      }
      if (_dispatcher.CheckAccess()) Apply();
      else if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke(new Action(Apply));
   }
   private void SpectralChanged(object? sender, NotifyCollectionChangedEventArgs e) => StationsChanged(sender, e);
   private void UpdateDevices()
   {
      string Name(Guid? id)
      {
         if (_hardware.Devices.FirstOrDefault(d => d.Id == id) is not { } device) return "—";
         var state = _hardware.GetRuntime(device.Id);
         if (_deviceStates.Add(state)) PropertyChangedEventManager.AddHandler(state, HardwareChanged, "");
         var status = state.Status switch
         {
            Models.HardwareConnectionStatus.Connected => "已连接",
            Models.HardwareConnectionStatus.Connecting => "连接中",
            Models.HardwareConnectionStatus.Reconnecting => "正在重连",
            Models.HardwareConnectionStatus.Disconnecting => "断开中",
            Models.HardwareConnectionStatus.Failed => $"连接失败：{state.Message}",
            _ => "未连接"
         };
         return $"{device.Name} · {status}";
      }
      foreach (var s in Stations)
         s.Devices = s.Model.Info?.DeviceBindings is { Count: > 0 } bindings
            ? string.Join(" · ", bindings.Select(b => $"{b.Key}：{Name(b.DeviceId)}")) : "未配置设备";
   }
   private void HardwareChanged(object? sender, PropertyChangedEventArgs e)
   { if (_active && e.PropertyName is nameof(HardwareRuntime.Status) or nameof(HardwareRuntime.Message)) UpdateDevices(); }
   [RelayCommand(CanExecute = nameof(CanSelectBars))]
   private void SelectAll() { if (!CanSelectBars) return; foreach (var bar in Bars) bar.IsSelected = CanSelectBar(bar); NotifyState(); }
   private bool CanSelectBar(OperationBarViewModel bar) => bar.Mode == Settings?.Mode && bar.CanSelect;
   [RelayCommand(CanExecute = nameof(CanSelectBars))]
   private void ClearSelection() { if (!CanSelectBars) return; foreach (var bar in Bars) bar.IsSelected = false; NotifyState(); }
   [RelayCommand(CanExecute = nameof(CanSelectBars))]
   private void SpecifySlots()
   {
      if (!CanSelectBars) return;
      try
      {
         var selected = new HashSet<int>();
         var tokens = SlotInput.Replace('，', ',').Replace('、', ',').Split(new[] { ',', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
         if (tokens.Length == 0) throw new InvalidOperationException("请输入孔号，例如 1,3,8-12。");
         foreach (var token in tokens)
         {
            var range = token.Split('-');
            if (range.Length is < 1 or > 2 || !int.TryParse(range[0], out var start)
                || !int.TryParse(range[^1], out var end) || start < 1 || end < start || end > Bars.Count)
               throw new InvalidOperationException($"孔号“{token}”无效。");
            for (var i = start; i <= end; i++) selected.Add(i);
         }
         if (Bars.Any(b => selected.Contains(b.SlotNumber) && !CanSelectBar(b))) throw new InvalidOperationException("所选孔位包含空孔或不可继续测试的 Bar。");
         foreach (var b in Bars) b.IsSelected = selected.Contains(b.SlotNumber);
         Message = ""; NotifyState();
      }
      catch (Exception ex) { Message = ex.Message; }
   }
   [RelayCommand]
   private void SelectMagazine(MagazineSelection? selection)
   {
      if (selection is null) return;
      if (selection.Mode == MagazineSelectionMode.Browse || !IsSelecting || !CanSelectBars)
      { InspectBar(selection.Bars.FirstOrDefault()); return; }
      if (selection.Mode == MagazineSelectionMode.Replace) foreach (var b in Bars) b.IsSelected = false;
      foreach (var b in selection.Bars.Where(CanSelectBar))
         b.IsSelected = selection.Mode == MagazineSelectionMode.Toggle ? !b.IsSelected : selection.Mode != MagazineSelectionMode.Remove;
      NotifyState();
   }
   [RelayCommand]
   private void SelectStation(OperationStationViewModel? station) { SelectedStation = station; SelectedResult = null; DetailTab = 0; RefreshCharts(); }
   [RelayCommand]
   private void InspectBar(OperationBarViewModel? bar)
   {
      if (bar is null || !bar.IsLoaded) return;
      SelectedResult = null; SelectedBar = bar; DetailTab = 1;
      if (bar.Mode != OperationMode.Independent && bar.Stages.FirstOrDefault() is { } stage)
         SelectedStation = Stations.FirstOrDefault(s => s.Id == stage.StationId) ?? SelectedStation;
      RefreshCharts();
   }
   [RelayCommand] private void InspectChip(OperationChipViewModel? chip) { SelectedResult = null; SelectedChip = chip; RefreshCharts(); }
   [RelayCommand] private void InspectStage(OperationBarStage? stage) { SelectedResult = null; SelectedStation = Stations.FirstOrDefault(s => s.Id == stage?.StationId); RefreshCharts(); }
   [RelayCommand]
   private void PinStation(OperationStationViewModel? station)
   {
      if (station is null) return;
      if (!station.IsPinned && Stations.Count(s => s.IsPinned) >= 4) { Message = "最多对比 4 个工位。"; return; }
      station.IsPinned = !station.IsPinned;
      if (Stations.Count(s => s.IsPinned) >= 2) DetailTab = 2;
      RefreshCharts();
   }
   [RelayCommand]
   private void ToggleDock()
   {
      IsMagazineExpanded = false;
      if (IsDockMaximized)
      {
         IsDockMaximized = false;
         DockHeight = _expandedDockHeight;
      }
      IsDockExpanded = !IsDockExpanded;
   }
   [RelayCommand]
   private void ToggleDockMaximize()
   {
      IsMagazineExpanded = false;
      if (!IsDockExpanded) IsDockExpanded = true;
      if (IsDockMaximized)
      {
         IsDockMaximized = false;
         DockHeight = _expandedDockHeight;
         return;
      }
      if (DockHeight.IsAbsolute && DockHeight.Value > 38) _expandedDockHeight = DockHeight;
      IsDockMaximized = true;
      DockHeight = new GridLength(1, GridUnitType.Star);
   }
   [RelayCommand]
   private void ToggleMagazine()
   {
      if (IsDockMaximized) { IsDockMaximized = false; DockHeight = _expandedDockHeight; }
      IsMagazineExpanded = !IsMagazineExpanded;
      IsDockExpanded = true;
      DockHeight = IsMagazineExpanded ? new GridLength(1, GridUnitType.Star) : _expandedDockHeight;
      DockTab = 2;
   }
   private void RefreshCharts()
   {
      var next = new List<OperationChartViewModel>();
      if (DetailTab == 2)
      {
         foreach (var s in Stations.Where(s => s.IsPinned))
            foreach (var c in s.Charts.Where(c => c.ComparisonEnabled && c.PlotConfigId == ComparisonKind))
               next.Add(new($"{s.Id}:{c.Key}", $"{s.Name} · {c.Title}", c.Subtitle, c.XLabel, c.YLabel) { Series = c.Series,PlotConfigId=c.PlotConfigId, IsMeasurementComplete = c.IsMeasurementComplete, ConfigurationSnapshot = c.ConfigurationSnapshot, HistoricalConfiguration = c.HistoricalConfiguration });
         UpdateCharts(next);
         return;
      }
      OperationResultRow? record = DetailTab == 1 ? SelectedResult : null;
      if (record is null && DetailTab == 1 && SelectedChip is { } chip && SelectedStation is { } station) chip.Records.TryGetValue(station.Id, out record);
      var charts = record?.Charts ?? SelectedStation?.Charts.ToArray() ?? Array.Empty<OperationChartViewModel>();
      foreach (var chart in charts)
      {
         if (DetailTab == 0) next.Add(chart);
         else next.Add(new(chart.Key, chart.Title, chart.Subtitle, chart.XLabel, chart.YLabel)
            { Series = record?.Measurement.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>(),PlotConfigId=chart.PlotConfigId,
              IsMeasurementComplete = record is not null, HistoricalConfiguration = record is null ? null : chart.ConfigurationSnapshot?.Snapshot() });
      }
      UpdateCharts(next);
   }
   private void UpdateCharts(IReadOnlyList<OperationChartViewModel> next)
   {
      if (DetailTab == 0 && Charts.SequenceEqual(next)) return;
      if (DetailTab != 0 && Charts.Count == next.Count && Charts.Zip(next).All(p =>
         p.First.Key == p.Second.Key && p.First.Title == p.Second.Title && p.First.Subtitle == p.Second.Subtitle)
         && !Charts.Any(c => Stations.Any(s => s.Charts.Contains(c))))
      {
         for (var i = 0; i < next.Count; i++) { Charts[i].Series = next[i].Series; Charts[i].PlotConfigId = next[i].PlotConfigId; Charts[i].HistoricalConfiguration = next[i].HistoricalConfiguration; Charts[i].IsMeasurementComplete = next[i].IsMeasurementComplete; }
         return;
      }
      Charts.Replace(next);
      RebuildChartRows();
      if (ExpandedChart is not null && !Charts.Contains(ExpandedChart)) CloseChart();
   }
   private IEnumerable<OperationResultRow> FilteredRecords() => _records.Where(r =>
      (string.IsNullOrEmpty(ResultStationKey) || r.StationId.ToString() == ResultStationKey)
      && (string.IsNullOrEmpty(ResultBarKey) || r.Bar.Id.ToString() == ResultBarKey)
      && (string.IsNullOrWhiteSpace(ResultChip) || r.ChipNumber.ToString() == ResultChip.Trim())
      && (ResultVerdict == "全部" || r.Verdict == ResultVerdict));
   private void RefreshResults()
   {
      Results.Clear(); foreach (var row in FilteredRecords().Reverse().Take(200)) Results.Add(row);
      ExportCommand.NotifyCanExecuteChanged();
   }
   private bool CanExport() => FilteredRecords().Any();
   internal string CreateCsv()
   {
      string Cell(object? value)
      {
         var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
         if (text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text;
         return '"' + text.Replace("\"", "\"\"") + '"';
      }
      var lines = new List<string> { "时间,上料盒,孔位,Bar,Bar ID,Chip,工位,工位 ID,模式,判定,Po(mW),Vf(V),波长(nm),产品,批次,晶圆,分档结果(JSON),合格条件结果(JSON)" };
      lines.AddRange(FilteredRecords().Select(r => string.Join(",", new object?[] { r.Time.ToString("O"), r.Bar.Box,
         r.Bar.SlotNumber, r.BarName, r.Bar.Id, r.ChipNumber, r.StationName, r.StationId,
         r.Mode == OperationMode.Sequential ? "依次测试" : "独立测试", r.Verdict, r.Measurement.Power,
         r.Measurement.Voltage, r.Measurement.Wavelength, r.Product, r.Batch, r.Wafer,
         Newtonsoft.Json.JsonConvert.SerializeObject(r.Measurement.Grades, new Newtonsoft.Json.Converters.StringEnumConverter()),
         Newtonsoft.Json.JsonConvert.SerializeObject(r.Measurement.Qualification, new Newtonsoft.Json.Converters.StringEnumConverter()) }.Select(Cell))));
      return string.Join(Environment.NewLine, lines);
   }
   [RelayCommand(CanExecute = nameof(CanExport))]
   private void Export()
   {
      try { OperationExportService.Save(CreateCsv()); }
      catch (Exception ex) { Message = $"导出失败：{ex.Message}"; }
   }
   private void NotifyState()
   {
      foreach (var property in new[] { nameof(CanEdit), nameof(CanSelectBars), nameof(IsBusy), nameof(IsIndependent), nameof(SelectionSummary),
         nameof(CompletedBars), nameof(CompletedChips), nameof(Yield), nameof(OkChips), nameof(NgChips), nameof(HasYieldData),
         nameof(RecordCount), nameof(ControlScope), nameof(StartHint), nameof(BarMetricTitle), nameof(ChipMetricTitle),
         nameof(YieldMetricTitle), nameof(YieldTitle), nameof(MagazineStatusScope) }) RaisePropertyChanged(property);
      RaisePropertyChanged(nameof(CanOpenModels));
      OpenModelDialogCommand.NotifyCanExecuteChanged();
      if (Settings is not null) Settings.IsLocked = IsBusy || _savingSettings || _switchingModel || !IsReady;
      foreach (var s in Stations)
      {
         var pending = IsIndependent ? PendingBars(s, true).ToArray() : Array.Empty<OperationBarViewModel>();
         s.PendingCount = pending.Length;
         s.PendingBars = string.Join(Environment.NewLine, pending.Select(b => $"孔位 {b.SlotLabel} · {b.Name}"));
         s.RefreshCommands();
      }
      RaisePropertyChanged(nameof(FlowSummary));
      SelectAllCommand.NotifyCanExecuteChanged(); ClearSelectionCommand.NotifyCanExecuteChanged();
      SpecifySlotsCommand.NotifyCanExecuteChanged(); OpenSettingsCommand.NotifyCanExecuteChanged();
      NewMagazineTypeCommand.NotifyCanExecuteChanged(); SwitchMagazineCommand.NotifyCanExecuteChanged();
      RaisePropertyChanged(nameof(CanChooseMagazine));
      if (MagazineDraft is not null) MagazineDraft.IsReadOnly = IsBusy || !IsReady;
      StartCommand.NotifyCanExecuteChanged(); RetestCommand.NotifyCanExecuteChanged(); PauseCommand.NotifyCanExecuteChanged(); ResumeCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
   }
   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      _active = true;
      RaisePropertyChanged(nameof(OperatorName));
      if (_initialized && !IsBusy && _configurationPending) SynchronizeStations();
      if (_initialized) UpdateDevices();
   }
   public void OnNavigatedFrom(NavigationContext navigationContext)
   {
      CloseChart();
      CloseMagazineSettings();
      _active = false; _loadVersion++;
      if (!_initialized) _initialization = null;
   }
}
