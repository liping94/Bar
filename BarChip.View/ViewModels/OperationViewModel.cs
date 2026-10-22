using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using BarChip.PermissionControl;
using HandyControl.Tools.Extension;
using BarChip.View.Views;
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
   private readonly AppContext _context;
   private readonly IOperationExecutionFactory _execution;
   private readonly HardwareService _hardware;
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
   private readonly HashSet<HardwareRuntime> _deviceStates = new();

   public OperationViewModel(AppContext context, IOperationExecutionFactory execution, HardwareService hardware)
   {
      _context = context; _execution = execution; _hardware = hardware;
      StationView = CollectionViewSource.GetDefaultView(Stations);
      StationView.Filter = item => item is OperationStationViewModel s
         && (string.IsNullOrWhiteSpace(Search) || s.Name.Contains(Search, StringComparison.OrdinalIgnoreCase))
         && (StationStatusFilter == "全部" || s.StatusText == StationStatusFilter);
      WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context,
         nameof(context.StationConfigurationChanged), (_, _) =>
         {
            if (_active && _initialized) SynchronizeStations(); else _configurationPending = true;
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
   public ICollectionView StationView { get; }
   public OperationCollection<OperationBarViewModel> Bars { get; } = new();
   public ObservableCollection<OperationResultRow> Results { get; } = new();
   public ObservableCollection<OperationLog> Logs { get; } = new();
   public OperationCollection<OperationChartViewModel> Charts { get; } = new();
   public OperationCollection<OperationChartRow> ChartRows { get; } = new();
   public OperationCollection<OperationFilter> ResultStations { get; } = new();
   public OperationCollection<OperationFilter> ResultBars { get; } = new();
   public IReadOnlyList<OperationModeItem> Modes => OperationModes.All;
   public string[] StationStatuses { get; } = { "全部", "待机", "测试中", "已暂停", "已完成", "故障", "已中断" };
   public string[] Verdicts { get; } = { "全部", "OK", "NG", "未判定" };
   public string[] ComparisonKinds { get; } = { "光谱", "LIV" };
   public OperationCondition? Settings { get; private set => SetProperty(ref field, value); }
   public bool IsIndependent => Settings?.Mode == OperationMode.Independent;
   public bool IsBusy => _jobs.Count > 0;
   public bool CanEdit => !IsBusy && IsReady && !_savingSettings;
   public bool IsReady => _initialized && !IsLoading && string.IsNullOrEmpty(LoadError);
   public bool IsLoading { get; private set => SetProperty(ref field, value); } = true;
   public string LoadError { get; private set => SetProperty(ref field, value); } = "";
   public string OperatorName => AccountInfo.Instance.User?.EffectiveDisplayName ?? "—";
   public string MagazineSummary => $"{BoxColumns} 列 × {BoxRows} 孔 · {Settings?.ChipsPerBar ?? 24} Chip / Bar";
   public int BoxColumns { get; private set => SetProperty(ref field, value); } = 2;
   public int BoxRows { get; private set => SetProperty(ref field, value); } = 17;
   public bool IsSelecting { get; set => SetProperty(ref field, value); } = true;
   public bool IsDockExpanded { get; set => SetProperty(ref field, value); } = true;
   public bool IsMagazineExpanded { get; private set => SetProperty(ref field, value); }
   public int DockTab { get; set => SetProperty(ref field, value); }
   public string SlotInput { get; set => SetProperty(ref field, value); } = "";
   public string Message { get; private set => SetProperty(ref field, value); } = "";
   public string Search { get; set { if (SetProperty(ref field, value)) StationView.Refresh(); } } = "";
   public string StationStatusFilter { get; set { if (SetProperty(ref field, value)) StationView.Refresh(); } } = "全部";
   public OperationStationViewModel? AssignmentStation { get; set => SetProperty(ref field, value); }
   public OperationStationViewModel? SelectedStation
   {
      get;
      set { if (SetProperty(ref field, value)) { RefreshCharts(); RaisePropertyChanged(nameof(DetailTitle)); } }
   }
   public OperationBarViewModel? SelectedBar
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         SelectedChip = value?.Chips.FirstOrDefault();
         RefreshCharts(); RaisePropertyChanged(nameof(DetailTitle));
      }
   }
   public OperationChipViewModel? SelectedChip { get; set { if (SetProperty(ref field, value)) RefreshCharts(); } }
   public int DetailTab { get; set { if (SetProperty(ref field, value)) { RefreshCharts(); RaisePropertyChanged(nameof(DetailTitle)); } } }
   public string DetailTitle => DetailTab == 1 ? SelectedBar?.Name ?? "Bar" : DetailTab == 2 ? "曲线对比" : SelectedStation?.Name ?? "工位";
   public string ComparisonKind { get; set { if (SetProperty(ref field, value)) RefreshCharts(); } } = "光谱";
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
   public int CompletedBars => Bars.Count(b => b.State == OperationState.Completed);
   public int CompletedChips => Bars.Sum(b => b.CompletedChips);
   public string Yield
   {
      get { var judged = Bars.Sum(b => b.OkChips + b.NgChips); return judged == 0 ? "—" : $"{100d * Bars.Sum(b => b.OkChips) / judged:F1}%"; }
   }
   public int RecordCount => _records.Count;
   public string StartLabel => IsIndependent ? "全部开始" : "开始所选 Bar";
   public string ControlScope => IsIndependent ? "全部工位" : "当前测试";

   [RelayCommand]
   private Task LoadedAsync() => _initialization ??= InitializeAsync(_loadVersion);

   private async Task InitializeAsync(int version)
   {
      try
      {
         IsLoading = true; LoadError = "";
         await Dispatcher.Yield(DispatcherPriority.Background);
         await _context.InitParam;
         if (!_active || version != _loadVersion) return;
         OperationStartupMetrics.Mark("configuration-ready");
         Settings = _context.Condition!.OperationCondition ??= new();
         Settings.IsLocked = true;
         if (!_initialized)
         {
            var columns = Settings.MagazineColumns; var rows = Settings.SlotsPerColumn; var chips = Settings.ChipsPerBar;
            var mode = Settings.Mode; var box = $"{_boxSequence + 1:000}";
            var source = _context.Condition.StationConditions.ToArray();
            var prepared = await Task.Run(() => (Bars: PrepareMagazine(columns, rows, chips, mode, box),
               Stations: source.Select(s => new OperationStationViewModel(s, this)).ToArray()));
            if (!_active || version != _loadVersion) return;
            PropertyChangedEventManager.RemoveHandler(Settings, OnSettingsChanged, "");
            PropertyChangedEventManager.AddHandler(Settings, OnSettingsChanged, "");
            Stations.Replace(prepared.Stations);
            PublishMagazine(columns, rows, prepared.Bars);
            OperationStartupMetrics.Mark("stations-magazine-published");
         }
         if (!IsBusy) SynchronizeStations(_configurationPending);
         _initialized = true; IsLoading = false;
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
      foreach (var bar in Bars.Where(b => b.CanSelect))
      {
         bar.AssignedStationId = null; bar.AssignedStationName = ""; bar.Stages.Clear();
         bar.Mode = Settings!.Mode; bar.StatusText = IsIndependent ? "未分配" : "待测";
      }
      NotifyState(); RefreshCharts();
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
         Stations.Remove(removed);
         if (_spectralSources.Remove(removed.Id, out var previous)) CollectionChangedEventManager.RemoveHandler(previous, SpectralChanged);
         foreach (var bar in Bars.Where(b => b.CanSelect && b.AssignedStationId == removed.Id))
         { bar.AssignedStationId = null; bar.AssignedStationName = ""; bar.StatusText = "未分配"; }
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
      if (AssignmentStation is not null && !Stations.Contains(AssignmentStation)) AssignmentStation = null;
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
         s.Devices = $"{Name(s.Model.Info?.SourceMeterId)} · {Name(s.Model.Info?.SpectrometerId)}"
            + (s.Model.Info?.MotionControllerId is { } motionId ? $" · {Name(motionId)}" : "");
   }
   private void HardwareChanged(object? sender, PropertyChangedEventArgs e)
   { if (_active && e.PropertyName is nameof(HardwareRuntime.Status) or nameof(HardwareRuntime.Message)) UpdateDevices(); }
   private static OperationBarViewModel[] PrepareMagazine(int columns, int rows, int chips, OperationMode mode, string box)
   {
      if (columns is < 1 or > 8 || rows is < 1 or > 100 || chips is < 1 or > 1000)
         throw new InvalidOperationException("列数应为 1–8，孔数为 1–100，Chip 数为 1–1000。");
      return Enumerable.Range(1, columns * rows).Select(no => new OperationBarViewModel(no, chips, box)
         { Mode = mode, StatusText = mode == OperationMode.Independent ? "未分配" : "待测" }).ToArray();
   }
   private void PublishMagazine(int columns, int rows, IReadOnlyList<OperationBarViewModel> bars)
   {
      BoxColumns = columns; BoxRows = rows; _boxSequence++;
      Bars.Replace(bars);
      SelectedBar = Bars.FirstOrDefault();
      ResultBars.Replace(new[] { new OperationFilter("", "全部 Bar") }.Concat(_records.Select(r => r.Bar).Concat(Bars)
         .DistinctBy(b => b.Id).Select(b => new OperationFilter(b.Id.ToString(), $"{b.Box} / {b.Name}"))));
      NotifyState();
      RaisePropertyChanged(nameof(MagazineSummary));
   }

   internal OperationSettingsViewModel CreateSettingsDraft() => new(Settings!, !CanEdit, SaveSettingsAsync);
   [RelayCommand(CanExecute = nameof(IsReady))]
   private async Task OpenSettingsAsync()
   {
      await HandyControl.Controls.Dialog.Show(new OperationSettingsView { DataContext = CreateSettingsDraft() }, "HomePage")
         .GetResultAsync<bool>();
   }
   private async Task SaveSettingsAsync(OperationSettingsViewModel draft)
   {
      if (!CanEdit) throw new InvalidOperationException("测试期间不能修改运行设置。");
      _savingSettings = true; NotifyState();
      try
      {
         var dimensions = (draft.ColumnsValue, draft.RowsValue, draft.ChipsValue);
         var previous = (Settings!.MagazineColumns, Settings.SlotsPerColumn, Settings.ChipsPerBar);
         OperationBarViewModel[]? prepared = null;
         if (previous != dimensions)
         {
            var mode = Settings.Mode; var box = $"{_boxSequence + 1:000}";
            prepared = await Task.Run(() => PrepareMagazine(dimensions.Item1, dimensions.Item2, dimensions.Item3, mode, box));
         }
         try
         {
            (Settings.MagazineColumns, Settings.SlotsPerColumn, Settings.ChipsPerBar) = dimensions;
            if (!await _context.SaveAsync()) throw new IOException("保存运行设置失败。");
            if (prepared is not null) PublishMagazine(dimensions.Item1, dimensions.Item2, prepared);
            RaisePropertyChanged(nameof(MagazineSummary));
         }
         catch { (Settings.MagazineColumns, Settings.SlotsPerColumn, Settings.ChipsPerBar) = previous; throw; }
      }
      finally { _savingSettings = false; NotifyState(); }
   }
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void SelectAll() { foreach (var bar in Bars) bar.IsSelected = bar.CanSelect; NotifyState(); }
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void ClearSelection() { foreach (var bar in Bars) bar.IsSelected = false; NotifyState(); }
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void SpecifySlots()
   {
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
         if (Bars.Any(b => selected.Contains(b.SlotNumber) && !b.CanSelect)) throw new InvalidOperationException("所选孔位包含空孔或已开始测试的 Bar。");
         foreach (var b in Bars) b.IsSelected = selected.Contains(b.SlotNumber);
         Message = ""; NotifyState();
      }
      catch (Exception ex) { Message = ex.Message; }
   }
   [RelayCommand]
   private void SelectMagazine(MagazineSelection? selection)
   {
      if (selection is null) return;
      if (selection.Mode == MagazineSelectionMode.Browse || !IsSelecting || !CanEdit)
      { InspectBar(selection.Bars.FirstOrDefault()); return; }
      if (selection.Mode == MagazineSelectionMode.Replace) foreach (var b in Bars) b.IsSelected = false;
      foreach (var b in selection.Bars.Where(b => b.CanSelect))
         b.IsSelected = selection.Mode == MagazineSelectionMode.Toggle ? !b.IsSelected : selection.Mode != MagazineSelectionMode.Remove;
      NotifyState();
   }
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void AssignBars()
   {
      if (!IsIndependent || AssignmentStation is null) { Message = "请选择目标工位。"; return; }
      foreach (var b in Bars.Where(b => b.IsSelected && b.CanSelect))
      { b.AssignedStationId = AssignmentStation.Id; b.AssignedStationName = AssignmentStation.Name; b.StatusText = $"{AssignmentStation.Name} · 待测"; }
      Message = ""; NotifyState();
   }
   [RelayCommand]
   private void SelectStation(OperationStationViewModel? station) { SelectedStation = station; SelectedResult = null; DetailTab = 0; RefreshCharts(); }
   [RelayCommand]
   private void InspectBar(OperationBarViewModel? bar)
   {
      if (bar is null || !bar.IsLoaded) return;
      SelectedResult = null; SelectedBar = bar; DetailTab = 1;
      if (bar.Stages.FirstOrDefault() is { } stage) SelectedStation = Stations.FirstOrDefault(s => s.Id == stage.StationId) ?? SelectedStation;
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
   [RelayCommand] private void ToggleDock() { IsMagazineExpanded = false; IsDockExpanded = !IsDockExpanded; }
   [RelayCommand] private void ToggleMagazine() { IsMagazineExpanded = !IsMagazineExpanded; IsDockExpanded = true; DockTab = 2; }
   private void RefreshCharts()
   {
      var next = new List<OperationChartViewModel>();
      if (DetailTab == 2)
      {
         foreach (var s in Stations.Where(s => s.IsPinned))
            foreach (var c in s.Charts.Where(c => ComparisonKind == "LIV" ? c.Key == "liv" : c.Key.StartsWith("spectrum:")))
               next.Add(new($"{s.Id}:{c.Key}", $"{s.Name} · {c.Title}", c.Subtitle, c.XLabel, c.YLabel) { Series = c.Series });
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
            { Series = record?.Measurement.Curves.GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>() });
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
         for (var i = 0; i < next.Count; i++) Charts[i].Series = next[i].Series;
         return;
      }
      Charts.Replace(next);
      ChartRows.Replace(Enumerable.Range(0, (next.Count + 1) / 2)
         .Select(i => new OperationChartRow(next[i * 2], i * 2 + 1 < next.Count ? next[i * 2 + 1] : null)));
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
      var lines = new List<string> { "时间,上料盒,孔位,Bar,Bar ID,Chip,工位,工位 ID,模式,判定,Po(mW),Vf(V),波长(nm),产品,批次,晶圆" };
      lines.AddRange(FilteredRecords().Select(r => string.Join(",", new object?[] { r.Time.ToString("O"), r.Bar.Box,
         r.Bar.SlotNumber, r.BarName, r.Bar.Id, r.ChipNumber, r.StationName, r.StationId,
         r.Mode == OperationMode.Sequential ? "依次测试" : "独立测试", r.Verdict, r.Measurement.Power,
         r.Measurement.Voltage, r.Measurement.Wavelength, r.Product, r.Batch, r.Wafer }.Select(Cell))));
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
      foreach (var property in new[] { nameof(CanEdit), nameof(IsBusy), nameof(IsIndependent), nameof(SelectionSummary),
         nameof(CompletedBars), nameof(CompletedChips), nameof(Yield), nameof(RecordCount), nameof(StartLabel), nameof(ControlScope) }) RaisePropertyChanged(property);
      if (Settings is not null) Settings.IsLocked = IsBusy || _savingSettings || !IsReady;
      foreach (var s in Stations)
      { s.PendingCount = Bars.Count(b => b.AssignedStationId == s.Id && b.State is OperationState.Idle or OperationState.Queued); s.RefreshCommands(); }
      SelectAllCommand.NotifyCanExecuteChanged(); ClearSelectionCommand.NotifyCanExecuteChanged();
      SpecifySlotsCommand.NotifyCanExecuteChanged(); AssignBarsCommand.NotifyCanExecuteChanged(); OpenSettingsCommand.NotifyCanExecuteChanged();
      StartCommand.NotifyCanExecuteChanged(); PauseCommand.NotifyCanExecuteChanged(); ResumeCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
      StationView.Refresh();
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
      _active = false; _loadVersion++;
      if (!_initialized) _initialization = null;
   }
}
