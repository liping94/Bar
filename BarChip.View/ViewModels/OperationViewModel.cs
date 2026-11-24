using BarChip.Common.Serialization;
using BarChip.Flow.Operation;
using BarChip.View.Services.Csv;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Diagnostics;
using BarChip.View.Services.Operation;
using BarChip.View.Services.Plots;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models.Operation;
using BarChip.View.Models.Plots;
using BarChip.View.Store;
using BarChip.View.Uc;
using BarChip.View.Utils;
using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel : BarChip.Share.Localization.LocalizedBindableBase, INavigationAware
{
   /// <summary>
   /// 获取指定工位的独立曲线配置服务。
   /// </summary>
   /// <param name="stationId">工位的稳定标识。</param>
   /// <returns>指定工位的独立曲线配置服务。</returns>
   internal PlotTypeConfigurationService GetPlotTypes(Guid stationId) => _context.GetPlotTypes(stationId);
   /// <summary>
   /// 界面线程调度器。
   /// </summary>
   internal Dispatcher UiDispatcher => _dispatcher;
   private readonly AppContext _context;
   private readonly IOperationExecutionFactory _execution;
   private readonly HardwareService _hardware;
   private readonly BarChip.Flow.Export.ICsvReportExporter _csvExporter;
   private readonly ProductionResultStore _resultStore;
   private readonly List<OperationResultRowViewModel> _records = new();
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
   private GridLength _dockHeight = new(130);
   private GridLength _expandedDockHeight = new(130);
   private readonly HashSet<HardwareRuntime> _deviceStates = new();

   /// <summary>
   /// 初始化 OperationViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="execution">生产流程执行器工厂。</param>
   /// <param name="hardware">硬件访问服务。</param>
   /// <param name="csvExporter">CSV 报告服务。</param>
   public OperationViewModel(AppContext context, IOperationExecutionFactory execution, HardwareService hardware,
      BarChip.Flow.Export.ICsvReportExporter csvExporter, ProductionResultStore resultStore)
   {
      _context = context; _execution = execution; _hardware = hardware; _csvExporter = csvExporter;
      _resultStore = resultStore;
      WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), OnPermissionChanged);
      PropertyChangedEventManager.AddHandler(AccountInfo.Instance, OnAccountChanged, nameof(AccountInfo.User));
      WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context,
         nameof(context.StationPlotsChanged), (_, _) =>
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
         DisposeSignalSession();
      };
   }

   /// <summary>
   /// 工位集合。
   /// </summary>
   public OperationCollection<OperationStationViewModel> Stations { get; } = new();
   /// <summary>
   /// Bar 记录集合。
   /// </summary>
   public OperationCollection<OperationBarViewModel> Bars { get; } = new();
   /// <summary>
   /// 测试结果集合。
   /// </summary>
   public ObservableCollection<OperationResultRowViewModel> Results { get; } = new();
   /// <summary>
   /// 运行日志集合。
   /// </summary>
   public ObservableCollection<OperationLog> Logs { get; } = new();
   /// <summary>
   /// 图表集合。
   /// </summary>
   public OperationCollection<OperationChartViewModel> Charts { get; } = new();
   /// <summary>
   /// 图表行集合。
   /// </summary>
   public OperationCollection<OperationChartRowViewModel> ChartRows { get; } = new();
   /// <summary>
   /// 可选择的结果工位。
   /// </summary>
   public OperationCollection<OperationFilter> ResultStations { get; } = new();
   /// <summary>
   /// 可选择的结果 Bar。
   /// </summary>
   public OperationCollection<OperationFilter> ResultBars { get; } = new();
   /// <summary>
   /// 可选运行模式。
   /// </summary>
   public IReadOnlyList<OperationModeItem> Modes => OperationModes.All;
   /// <summary>
   /// 可选择的测试判定。
   /// </summary>
   public string[] Verdicts { get; } = { "全部", "OK", "NG", "未判定" };
   /// <summary>
   /// 可参与对比的曲线类型。
   /// </summary>
   private IEnumerable<Models.PlotTypeDefinition> ComparisonTypes => Stations.SelectMany(s => s.PlotTypes.GetAll())
      .Where(t => t.ComparisonEnabled && t.ActionIds.Length > 0).GroupBy(t => t.ConfigId).Select(g => g.First());
   /// <summary>
   /// 可用对比类别。
   /// </summary>
   public string[] ComparisonKinds => ComparisonTypes.Select(t => t.ConfigId).ToArray();
   /// <summary>
   /// 可选择的对比类型。
   /// </summary>
   public IReadOnlyList<PlotChoice<string>> ComparisonChoices => ComparisonTypes
      .Select(t => new PlotChoice<string>(t.ConfigId, t.Name)).ToArray();
   /// <summary>
   /// 在曲线类型配置变化后更新关联状态。
   /// </summary>
   private void OnPlotTypesChanged()
   {
      if (IsBusy) { _configurationPending = true; return; }
      RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
      if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
      if (_active && _initialized) SynchronizeStations(); else _configurationPending = true;
   }
   /// <summary>
   /// 配置参数。
   /// </summary>
   public OperationCondition? Settings { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 是否采用独立配置。
   /// </summary>
   public bool IsIndependent => Settings?.Mode == OperationMode.Independent;
   /// <summary>
   /// 是否正在执行操作。
   /// </summary>
   public bool IsBusy => _jobs.Count > 0;
   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   public bool CanEdit => !IsBusy && IsReady && !_savingSettings && !_switchingModel;
   /// <summary>
   /// 是否允许选择待测 Bar。
   /// </summary>
   public bool CanSelectBars => CanEdit;
   /// <summary>
   /// 是否已就绪。
   /// </summary>
   public bool IsReady => _initialized && !IsLoading && string.IsNullOrEmpty(LoadError);
   /// <summary>
   /// 是否正在加载。
   /// </summary>
   public bool IsLoading { get; private set => SetProperty(ref field, value); } = true;
   /// <summary>
   /// 配置加载错误。
   /// </summary>
   public string LoadError { get; private set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 操作员姓名。
   /// </summary>
   public string OperatorName => AccountInfo.Instance.User?.EffectiveDisplayName ?? "—";
   /// <summary>
   /// 在账号信息变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnAccountChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (_dispatcher.CheckAccess()) RaisePropertyChanged(nameof(OperatorName));
      else _dispatcher.BeginInvoke(new Action(() => RaisePropertyChanged(nameof(OperatorName))));
   }
   /// <summary>
   /// 料盒列数。
   /// </summary>
   public int BoxColumns { get; private set => SetProperty(ref field, value); } = 2;
   /// <summary>
   /// 料盒行数。
   /// </summary>
   public int BoxRows { get; private set => SetProperty(ref field, value); } = 17;
   /// <summary>
   /// 是否正在进行范围选择。
   /// </summary>
   public bool IsSelecting { get; set => SetProperty(ref field, value); } = true;
   /// <summary>
   /// 底部面板是否展开。
   /// </summary>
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
   /// <summary>
   /// 底部面板是否最大化。
   /// </summary>
   public bool IsDockMaximized { get => _isDockMaximized; private set => SetProperty(ref _isDockMaximized, value); }
   /// <summary>
   /// 底部停靠面板高度。
   /// </summary>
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
   /// <summary>
   /// 料盒面板是否展开。
   /// </summary>
   public bool IsMagazineExpanded { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 底部停靠面板的当前页签。
   /// </summary>
   public int DockTab { get; set => SetProperty(ref field, AuthorizedTab(value, new[] { "Results", "Logs", "Magazine" })); }
   /// <summary>
   /// 槽位范围输入。
   /// </summary>
   public string SlotInput { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 提示或日志消息。
   /// </summary>
   public string Message
   {
      get;
      private set
      {
         if (!SetProperty(ref field, value) || string.IsNullOrWhiteSpace(value)) return;
         // 提示集中交给主窗口，后台回调也统一回到 UI 线程。
         void Show() => HandyControl.Controls.Growl.Warning(new HandyControl.Data.GrowlInfo
         {
            Message = Language.LangService.Instance.TranslateMessage(value),
            Token = "HomePage",
            ShowCloseButton = true,
            WaitTime = 5
         });
         if (_dispatcher.CheckAccess()) Show();
         else _dispatcher.BeginInvoke(new Action(Show));
      }
   } = "";
   /// <summary>
   /// 当前选中的工位。
   /// </summary>
   public OperationStationViewModel? SelectedStation
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RefreshBarDisplay(); RefreshCharts(); NotifyState(); RaisePropertyChanged(nameof(DetailTitle));
      }
   }
   /// <summary>
   /// 当前选中的Bar 记录。
   /// </summary>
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
   /// <summary>
   /// 当前选中的芯片记录。
   /// </summary>
   public OperationChipViewModel? SelectedChip { get; set { if (SetProperty(ref field, value)) RefreshCharts(); } }
   /// <summary>
   /// 详情页签。
   /// </summary>
   public int DetailTab { get; set { if (SetProperty(ref field, AuthorizedTab(value, new[] { "Stations", "Chips", "Comparison" }))) { RefreshCharts(); RaisePropertyChanged(nameof(DetailTitle)); } } }
   /// <summary>
   /// 为当前用户选择可访问的结果页签。
   /// </summary>
   /// <param name="index">从零开始的索引。</param>
   /// <param name="pages">可导航页面集合。</param>
   /// <returns>当前用户可以访问的结果页签索引。</returns>
   private static int AuthorizedTab(int index, string[] pages)
   {
      if (index >= 0 && index < pages.Length && PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + "." + pages[index])) return index;
      return Array.FindIndex(pages, p => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + "." + p));
   }
   /// <summary>
   /// 在权限变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnPermissionChanged(object? sender, EventArgs e)
   {
      DetailTab = DetailTab; DockTab = DockTab; RefreshCharts(); NotifyState(); ExportCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 详情标题。
   /// </summary>
   [Language.LocalizedProperty] public string DetailTitle => DetailTab == 1 ? SelectedBar?.Name ?? "Bar" : DetailTab == 2 ? Language.LangService.Instance.GetValue("UiChartComparison") : SelectedStation?.Name ?? Language.LangService.Instance.GetValue("CsvTemplateStation");
   /// <summary>
   /// 当前对比类别。
   /// </summary>
   public string ComparisonKind { get; set { if (SetProperty(ref field, value)) RefreshCharts(); } } = "";
   /// <summary>
   /// 当前选中的操作结果。
   /// </summary>
   public OperationResultRowViewModel? SelectedResult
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
   /// <summary>
   /// 结果筛选使用的工位键。
   /// </summary>
   public string ResultStationKey { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "";
   /// <summary>
   /// 结果筛选使用的 Bar 键。
   /// </summary>
   public string ResultBarKey { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "";
   /// <summary>
   /// 当前查看的芯片结果。
   /// </summary>
   public string ResultChip { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "";
   /// <summary>
   /// 结果判定状态。
   /// </summary>
   public string ResultVerdict { get; set { if (SetProperty(ref field, value)) RefreshResults(); } } = "全部";
   /// <summary>
   /// 当前选择的摘要。
   /// </summary>
   [Language.LocalizedProperty] public string SelectionSummary => Language.LangService.Instance.Format("Ui0BarsSelected1Chips", Bars.Count(b => b.IsSelected), Bars.Where(b => b.IsSelected).Sum(b => b.ChipCount));
   /// <summary>
   /// 已完成测试的 Bar 数量。
   /// </summary>
   public int CompletedBars => TodaySummary.CompletedBars;
   /// <summary>
   /// 已完成测试的芯片数量。
   /// </summary>
   public int CompletedChips => TodaySummary.TotalChips;
   /// <summary>
   /// 合格芯片数量。
   /// </summary>
   public int OkChips => TodaySummary.OkChips;
   /// <summary>
   /// 不合格芯片数量。
   /// </summary>
   public int NgChips => TodaySummary.NgChips;
   /// <summary>
   /// Bar 统计指标标题。
   /// </summary>
   [Language.LocalizedProperty] public string BarMetricTitle => Language.LangService.Instance.GetValue("UiBarsCompletedToday");
   /// <summary>
   /// 芯片统计指标标题。
   /// </summary>
   [Language.LocalizedProperty] public string ChipMetricTitle => Language.LangService.Instance.GetValue("UiChipsCompletedToday");
   /// <summary>
   /// 良率指标标题。
   /// </summary>
   [Language.LocalizedProperty] public string YieldMetricTitle => Language.LangService.Instance.GetValue("UiTodaySYield");
   /// <summary>
   /// 良率面板标题。
   /// </summary>
   [Language.LocalizedProperty] public string YieldTitle => Language.LangService.Instance.GetValue("UiDeviceProductionYield");
   /// <summary>
   /// 料盒状态显示范围。
   /// </summary>
   [Language.LocalizedProperty] public string MagazineStatusScope => IsIndependent ? Language.LangService.Instance.Format("UiStatus0", SelectedStation?.Name ?? "—") : "";
   /// <summary>
   /// 是否已有可计算良率的结果。
   /// </summary>
   public bool HasYieldData => OkChips + NgChips > 0;
   /// <summary>
   /// 良率面板是否打开。
   /// </summary>
   public bool IsYieldOpen { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 可选择的良率图表模式。
   /// </summary>
   public string[] YieldChartModes { get; } = { "环形图", "柱状图" };
   /// <summary>
   /// 良率图表的显示模式。
   /// </summary>
   public string YieldChartMode { get; set => SetProperty(ref field, value); } = "环形图";
   /// <summary>
   /// 良率。
   /// </summary>
   public string Yield => TodaySummary.Yield;
   /// <summary>
   /// 测试记录数量。
   /// </summary>
   public int RecordCount => _records.Count;
   /// <summary>
   /// 运行控制范围。
   /// </summary>
   [Language.LocalizedProperty] public string ControlScope => IsIndependent ? Language.LangService.Instance.GetValue("UiAllStations") : Language.LangService.Instance.GetValue("UiFullLineFlow");
   /// <summary>
   /// 流程配置摘要。
   /// </summary>
   [Language.LocalizedProperty] public string FlowSummary => IsIndependent
      ? Language.LangService.Instance.Format("UiSharedRange0BarsPendingHere1", Bars.Count(b => b.IsSelected), SelectedStation?.PendingCount ?? 0)
      : Language.LangService.Instance.Format("UiStationOrder0", string.Join(" → ", Stations.Select(s => s.Name)));
   /// <summary>
   /// 启动条件提示。
   /// </summary>
   [Language.LocalizedProperty] public string StartHint => IsIndependent ? Language.LangService.Instance.GetValue("UiEachStationRunsItsFlowIndependentlyWithinTheShared") : Language.LangService.Instance.GetValue("UiEachSelectedBarCompletesAllStationsInOrder");

   /// <summary>
   /// 根据当前选择和运行状态刷新 Bar 显示。
   /// </summary>
   private void RefreshBarDisplay()
   {
      foreach (var bar in Bars.Concat(SelectedBar is { } selected ? new[] { selected } : Array.Empty<OperationBarViewModel>()).Distinct())
      { bar.DisplayStationId = SelectedStation?.Id; bar.RefreshTotals(); }
   }

   /// <summary>
   /// 切换良率。
   /// </summary>
   [RelayCommand]
   private void ToggleYield()
   {
      if (IsYieldOpen) return;
      RangeStart = DateTime.Today;
      RangeEnd = DateTime.Today.AddDays(1).AddSeconds(-1);
      IsYieldOpen = true;
      _ = QueryRangeSummaryAsync();
   }
   /// <summary>
   /// 关闭良率。
   /// </summary>
   [RelayCommand] private void CloseYield() => IsYieldOpen = false;

   /// <summary>
   /// 在页面加载后异步初始化内容。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private Task LoadedAsync() => _initialization ??= InitializeAsync(_loadVersion);

   /// <summary>
   /// 异步加载配置并初始化当前对象。
   /// </summary>
   /// <param name="version">数据或组件版本。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   private async Task InitializeAsync(int version)
   {
      try
      {
         IsLoading = true; LoadError = "";
         await Dispatcher.Yield(DispatcherPriority.Background);
         await _context.InitParam;
         await RefreshTodaySummaryAsync();
         if (!_active || version != _loadVersion) return;
         OperationStartupMetrics.Mark("configuration-ready");
         // 启动会恢复上次使用的型号，但不会触发手动切换事件；主动刷新已绑定的型号名称。
         RaisePropertyChanged(nameof(ActiveModelName));
         Settings = _context.Condition!.OperationCondition ??= new();
         Settings.IsLocked = true;
         if (!_initialized)
         {
            var type = Settings.MagazineTypes.Single(t => t.Id == Settings.SelectedMagazineTypeId);
            var mode = Settings.Mode; var box = $"{_boxSequence + 1:000}";
            var source = _context.Condition.StationConditions.ToArray();
            var prepared = await Task.Run(() => (Bars: PrepareMagazine(type, mode, box),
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
         IsLoading = false; LoadError = Language.LangService.Instance.Format("UiLoadFailed0", ex.GetBaseException().Message);
         RaisePropertyChanged(nameof(IsReady)); NotifyState();
      }
   }

   /// <summary>
   /// 加载设备集合。
   /// </summary>
   /// <param name="version">数据或组件版本。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   private async Task LoadDevicesAsync(int version)
   {
      try { await _hardware.InitializeAsync(); if (_active && version == _loadVersion) UpdateDevices(); }
      catch (Exception ex) { if (_active && version == _loadVersion) Message = Language.LangService.Instance.Format("UiDeviceCatalog0", ex.GetBaseException().Message); }
   }

   /// <summary>
   /// 重新尝试加载当前页面的数据。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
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
   /// <summary>
   /// 在配置参数变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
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
   /// <summary>
   /// 同步工位集合。
   /// </summary>
   /// <param name="refreshDefinitions">是否重新加载型号能力定义。</param>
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
      ResultStations.Replace(new[] { new OperationFilter("", Language.LangService.Instance.GetValue("UiAllStations")) }
         .Concat(Stations.Select(s => new OperationFilter(s.Id.ToString(), s.Name)))
         .Concat(_records.DistinctBy(r => r.StationId).Where(r => Stations.All(s => s.Id != r.StationId))
            .Select(r => new OperationFilter(r.StationId.ToString(), r.StationName))));
      ResultStationKey = ResultStations.Any(s => s.Key == filter) ? filter : "";
      RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
      if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
      RaisePropertyChanged(nameof(DetailTitle));
      UpdateDevices(); NotifyState(); RefreshCharts();
   }
   /// <summary>
   /// 在工位集合变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void StationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
   { if (_active) SynchronizeStations(); else _configurationPending = true; }

   /// <summary>
   /// 按工位提交实测温度；无有效读数时传 null。不会修改温控设置或运行状态。
   /// </summary>
   /// <param name="stationId">工位的稳定标识。</param>
   /// <param name="temperature">温度条件。</param>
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
   /// <summary>
   /// 在光谱配置变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void SpectralChanged(object? sender, NotifyCollectionChangedEventArgs e) => StationsChanged(sender, e);
   /// <summary>
   /// 更新设备集合。
   /// </summary>
   private void UpdateDevices()
   {
      string Name(Guid? id)
      {
         if (_hardware.Devices.FirstOrDefault(d => d.Id == id) is not { } device) return "—";
         var state = _hardware.GetRuntime(device.Id);
         if (_deviceStates.Add(state)) PropertyChangedEventManager.AddHandler(state, HardwareChanged, "");
         var status = state.Status switch
         {
            Models.HardwareConnectionStatus.Connected => Language.LangService.Instance.GetValue("UiConnected"),
            Models.HardwareConnectionStatus.Connecting => Language.LangService.Instance.GetValue("UiConnecting"),
            Models.HardwareConnectionStatus.Reconnecting => Language.LangService.Instance.GetValue("UiReconnecting"),
            Models.HardwareConnectionStatus.Disconnecting => Language.LangService.Instance.GetValue("UiDisconnecting"),
            Models.HardwareConnectionStatus.Failed => Language.LangService.Instance.Format("UiConnectionFailed0", state.Message),
            _ => Language.LangService.Instance.GetValue("UiDisconnected")
         };
         return $"{device.Name} · {status}";
      }
      foreach (var s in Stations)
         s.Devices = s.Model.Info?.DeviceBindings is { Count: > 0 } bindings
            ? string.Join(" · ", bindings.Select(b => $"{b.Key}：{Name(b.DeviceId)}")) : Language.LangService.Instance.GetValue("UiNoDevicesConfigured");
   }
   /// <summary>
   /// 在硬件访问服务变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void HardwareChanged(object? sender, PropertyChangedEventArgs e)
   { if (_active && e.PropertyName is nameof(HardwareRuntime.Status) or nameof(HardwareRuntime.Message)) UpdateDevices(); }
   /// <summary>
   /// 选择全部条目。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSelectBars))]
   private void SelectAll() { if (!CanSelectBars) return; foreach (var bar in Bars) bar.IsSelected = CanSelectBar(bar); NotifyState(); }
   /// <summary>
   /// 判断指定 Bar 是否允许选择。
   /// </summary>
   /// <param name="bar">Bar 记录。</param>
   /// <returns>指定 Bar 是否允许选择的判断结果。</returns>
   private bool CanSelectBar(OperationBarViewModel bar) => bar.Mode == Settings?.Mode && bar.CanSelect;
   /// <summary>
   /// 清除当前选择。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSelectBars))]
   private void ClearSelection() { if (!CanSelectBars) return; foreach (var bar in Bars) bar.IsSelected = false; NotifyState(); }
   /// <summary>
   /// 根据用户输入选择待测槽位范围。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSelectBars))]
   private void SpecifySlots()
   {
      if (!CanSelectBars) return;
      try
      {
         var selected = new HashSet<int>();
         var tokens = SlotInput.Replace('，', ',').Replace('、', ',').Split(new[] { ',', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
         if (tokens.Length == 0) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiEnterSlotNumbersEG13812"));
         foreach (var token in tokens)
         {
            var range = token.Split('-');
            if (range.Length is < 1 or > 2 || !int.TryParse(range[0], out var start)
                || !int.TryParse(range[^1], out var end) || start < 1 || end < start || end > Bars.Count)
               throw new InvalidOperationException(Language.LangService.Instance.Format("UiInvalidSlotNumber0", token));
            for (var i = start; i <= end; i++) selected.Add(i);
         }
         if (Bars.Any(b => selected.Contains(b.SlotNumber) && !CanSelectBar(b))) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiSelectedSlotsIncludeEmptySlotsOrBarsThatCannot"));
         foreach (var b in Bars) b.IsSelected = selected.Contains(b.SlotNumber);
         Message = ""; NotifyState();
      }
      catch (Exception ex) { Message = ex.Message; }
   }
   /// <summary>
   /// 选择料盒。
   /// </summary>
   /// <param name="selection">当前选择。</param>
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
   /// <summary>
   /// 选择工位。
   /// </summary>
   /// <param name="station">工位。</param>
   [RelayCommand]
   private void SelectStation(OperationStationViewModel? station) { SelectedStation = station; SelectedResult = null; DetailTab = 0; RefreshCharts(); }
   /// <summary>
   /// 显示指定 Bar 的测试结果。
   /// </summary>
   /// <param name="bar">Bar 记录。</param>
   [RelayCommand]
   private void InspectBar(OperationBarViewModel? bar)
   {
      if (bar is null || !bar.IsLoaded) return;
      SelectedResult = null; SelectedBar = bar; DetailTab = 1;
      if (bar.Mode != OperationMode.Independent && bar.Stages.FirstOrDefault() is { } stage)
         SelectedStation = Stations.FirstOrDefault(s => s.Id == stage.StationId) ?? SelectedStation;
      RefreshCharts();
   }
   /// <summary>
   /// 显示指定芯片的测试结果。
   /// </summary>
   /// <param name="chip">芯片记录。</param>
   [RelayCommand] private void InspectChip(OperationChipViewModel? chip) { SelectedResult = null; SelectedChip = chip; RefreshCharts(); }
   /// <summary>
   /// 显示指定工位阶段的测试结果。
   /// </summary>
   /// <param name="stage">当前工位阶段。</param>
   [RelayCommand] private void InspectStage(OperationBarStageViewModel? stage) { SelectedResult = null; SelectedStation = Stations.FirstOrDefault(s => s.Id == stage?.StationId); RefreshCharts(); }
   /// <summary>
   /// 固定或取消固定当前工位的显示。
   /// </summary>
   /// <param name="station">工位。</param>
   [RelayCommand]
   private void PinStation(OperationStationViewModel? station)
   {
      if (station is null) return;
      if (!station.IsPinned && Stations.Count(s => s.IsPinned) >= 4) { Message = Language.LangService.Instance.GetValue("UiCompareUpTo4Stations"); return; }
      station.IsPinned = !station.IsPinned;
      if (Stations.Count(s => s.IsPinned) >= 2) DetailTab = 2;
      RefreshCharts();
   }
   /// <summary>
   /// 切换底部结果面板的展开状态。
   /// </summary>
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
   /// <summary>
   /// 切换底部结果面板的最大化状态。
   /// </summary>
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
   /// <summary>
   /// 切换料盒。
   /// </summary>
   [RelayCommand]
   private void ToggleMagazine()
   {
      if (IsDockMaximized) { IsDockMaximized = false; DockHeight = _expandedDockHeight; }
      IsMagazineExpanded = !IsMagazineExpanded;
      IsDockExpanded = true;
      DockHeight = IsMagazineExpanded ? new GridLength(1, GridUnitType.Star) : _expandedDockHeight;
      DockTab = 2;
   }
   /// <summary>
   /// 刷新图表集合。
   /// </summary>
   private void RefreshCharts()
   {
      if (AuthorizedTab(DetailTab, new[] { "Stations", "Chips", "Comparison" }) != DetailTab || DetailTab < 0)
      { UpdateCharts(Array.Empty<OperationChartViewModel>()); return; }
      var next = new List<OperationChartViewModel>();
      if (DetailTab == 0)
      {
         RebuildStationChartRows();
         UpdateCharts(Stations.SelectMany(s => s.Charts).ToArray());
         return;
      }
      if (DetailTab == 2)
      {
         foreach (var s in Stations.Where(s => s.IsPinned))
            foreach (var c in s.Charts.Where(c => c.ComparisonEnabled && c.PlotConfigId == ComparisonKind))
               next.Add(new($"{s.Id}:{c.Key}", c.Title, c.Subtitle, c.XLabel, c.YLabel)
               {
                  StationName = s.Name, StationLabelColor = s.LabelColor,
                  Series = c.Series, PlotConfigId = c.PlotConfigId, PlotTypes = c.PlotTypes, ActionId = c.ActionId,
                  NodeId = c.NodeId, ScanNumber = c.ScanNumber, IsMeasurementComplete = c.IsMeasurementComplete,
                  NodeName = c.NodeName, PointId = c.PointId, PointName = c.PointName,
                  AcquisitionState = c.AcquisitionState, AcquisitionError = c.AcquisitionError,
                  ConfigurationSnapshot = c.ConfigurationSnapshot, HistoricalConfiguration = c.HistoricalConfiguration
               });
         UpdateCharts(next);
         return;
      }
      OperationResultRowViewModel? record = DetailTab == 1 ? SelectedResult : null;
      if (record is null && DetailTab == 1 && SelectedChip is { } chip && SelectedStation is { } station) chip.Records.TryGetValue(station.Id, out record);
      var charts = record?.Charts ?? SelectedStation?.Charts.ToArray() ?? Array.Empty<OperationChartViewModel>();
      foreach (var chart in charts)
      {
         if (DetailTab == 0) next.Add(chart);
         else next.Add(new(chart.Key, chart.Title, chart.Subtitle, chart.XLabel, chart.YLabel)
            { StationName = chart.StationName, StationLabelColor = chart.StationLabelColor,
              NodeName = chart.NodeName, PointId = chart.PointId, PointName = chart.PointName,
              AcquisitionState = record is null ? OperationChartState.Pending : chart.AcquisitionState,
              AcquisitionError = record is null ? "" : chart.AcquisitionError,
              Series = record is null ? Array.Empty<OperationCurveSeries>() : HistoricalCurves(record).GetValueOrDefault(chart.Key) ?? Array.Empty<OperationCurveSeries>(),PlotConfigId=chart.PlotConfigId, PlotTypes=chart.PlotTypes, ActionId=chart.ActionId, NodeId=chart.NodeId, ScanNumber=chart.ScanNumber,
              IsMeasurementComplete = record is not null, HistoricalConfiguration = record is null ? null : chart.ConfigurationSnapshot });
      }
      UpdateCharts(next);
   }
   /// <summary>
   /// 更新图表集合。
   /// </summary>
   /// <param name="next">准备替换的新内容。</param>
   private void UpdateCharts(IReadOnlyList<OperationChartViewModel> next)
   {
      if (DetailTab == 0 && Charts.SequenceEqual(next)) return;
      if (DetailTab != 0 && Charts.Count == next.Count && Charts.Zip(next).All(p =>
         p.First.Key == p.Second.Key && p.First.Title == p.Second.Title && p.First.StationName == p.Second.StationName && p.First.Subtitle == p.Second.Subtitle
         && ReferenceEquals(p.First.PlotTypes, p.Second.PlotTypes))
         && !Charts.Any(c => Stations.Any(s => s.Charts.Contains(c))))
      {
         for (var i = 0; i < next.Count; i++) { Charts[i].StationLabelColor = next[i].StationLabelColor; Charts[i].Series = next[i].Series; Charts[i].PlotConfigId = next[i].PlotConfigId; Charts[i].HistoricalConfiguration = next[i].HistoricalConfiguration; Charts[i].IsMeasurementComplete = next[i].IsMeasurementComplete; Charts[i].AcquisitionState = next[i].AcquisitionState; Charts[i].AcquisitionError = next[i].AcquisitionError; }
         return;
      }
      Charts.Replace(next);
      RebuildChartRows();
      if (ExpandedChart is not null && !Charts.Contains(ExpandedChart)) CloseChart();
   }
   /// <summary>
   /// 取得符合当前 Bar、工位和判定筛选的记录。
   /// </summary>
   /// <returns>符合当前筛选条件的测试记录集合。</returns>
   private IEnumerable<OperationResultRowViewModel> FilteredRecords() => _records.Where(r =>
      (string.IsNullOrEmpty(ResultStationKey) || r.StationId.ToString() == ResultStationKey)
      && (string.IsNullOrEmpty(ResultBarKey) || r.Bar.Id.ToString() == ResultBarKey)
      && (string.IsNullOrWhiteSpace(ResultChip) || r.ChipNumber.ToString() == ResultChip.Trim())
      && (ResultVerdict == "全部" || r.Verdict == ResultVerdict));
   /// <summary>
   /// 刷新测试结果集合。
   /// </summary>
   private void RefreshResults()
   {
      Results.Clear(); foreach (var row in FilteredRecords().Reverse().Take(200)) Results.Add(row);
      ExportCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 判断当前是否具有可导出的测试结果。
   /// </summary>
   /// <returns>当前是否具有可导出的测试结果的判断结果。</returns>
   private bool CanExport() => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Results") && FilteredRecords().Any();
   /// <summary>
   /// 将当前筛选的测试记录转换为 CSV 文本。
   /// </summary>
   /// <returns>当前筛选结果的 CSV 文本。</returns>
   internal string CreateCsv()
   {
      PermissionSession.Current.Demand(ApplicationPermissions.Operation + ".Results");
      string Cell(object? value)
      {
         var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
         if (text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text;
         return '"' + text.Replace("\"", "\"\"") + '"';
      }
      var lines = new List<string> { Language.LangService.Instance.GetValue("UiTimeMagazineSlotBarBarIDChipStationStation") };
      lines.AddRange(FilteredRecords().Select(r => string.Join(",", new object?[] { r.Time.ToString("O"), r.Bar.Box,
         r.Bar.SlotNumber, r.BarName, r.Bar.Id, r.ChipNumber, r.StationName, r.StationId,
         r.Mode == OperationMode.Sequential ? Language.LangService.Instance.GetValue("UiSequentialTesting") : Language.LangService.Instance.GetValue("UiIndependentTesting"), r.Verdict, r.Measurement.Power,
         r.Measurement.Voltage, r.Measurement.Wavelength, r.Product, r.Batch, r.Wafer,
         Newtonsoft.Json.JsonConvert.SerializeObject(r.Measurement.Grades, new Newtonsoft.Json.Converters.StringEnumConverter()),
         Newtonsoft.Json.JsonConvert.SerializeObject(r.Measurement.Qualification, new Newtonsoft.Json.Converters.StringEnumConverter()) }.Select(Cell))));
      return string.Join(Environment.NewLine, lines);
   }
   /// <summary>
   /// 导出当前筛选的测试记录。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanExport))]
   private void Export()
   {
      try { OperationExportService.Save(CreateCsv()); }
      catch (Exception ex) { Message = Language.LangService.Instance.Format("UiExportFailed0", Language.LangService.Instance.TranslateMessage(ex.Message)); }
   }
   /// <summary>
   /// 通知更新运行状态。
   /// </summary>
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
         s.PendingBars = string.Join(Environment.NewLine, pending.Select(b => Language.LangService.Instance.Format("UiSlot01", b.SlotLabel, b.Name)));
         s.RefreshCommands();
      }
      RaisePropertyChanged(nameof(FlowSummary));
      SelectAllCommand.NotifyCanExecuteChanged(); ClearSelectionCommand.NotifyCanExecuteChanged();
      SpecifySlotsCommand.NotifyCanExecuteChanged(); OpenSettingsCommand.NotifyCanExecuteChanged();
      NewMagazineTypeCommand.NotifyCanExecuteChanged(); SwitchMagazineCommand.NotifyCanExecuteChanged();
      RaisePropertyChanged(nameof(CanChooseMagazine));
      if (MagazineDraft is not null) MagazineDraft.IsReadOnly = IsBusy || !IsReady;
      StartCommand.NotifyCanExecuteChanged(); PauseCommand.NotifyCanExecuteChanged(); ResumeCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 判断当前页面实例能否复用于本次导航。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   /// <returns>当前页面实例能否复用于本次导航的判断结果。</returns>
   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   /// <summary>
   /// 接收导航参数并刷新当前页面的数据。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      _active = true;
      RaisePropertyChanged(nameof(OperatorName));
      if (_initialized && !IsBusy && _configurationPending) SynchronizeStations();
      if (_initialized) UpdateDevices();
   }
   /// <summary>
   /// 处理离开页面时的状态保存和清理。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   public void OnNavigatedFrom(NavigationContext navigationContext)
   {
      CloseChart();
      CloseMagazineSettings();
      _active = false; _loadVersion++;
      if (!_initialized) _initialization = null;
   }
}
