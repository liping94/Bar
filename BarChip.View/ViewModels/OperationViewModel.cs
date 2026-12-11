using BarChip.Flow.Operation;
using BarChip.PermissionControl;
using BarChip.Share.Services;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models.Operation;
using BarChip.View.Models.Plots;
using BarChip.View.Services.Devices;
using BarChip.View.Services.Diagnostics;
using BarChip.View.Services.Operation;
using BarChip.View.Services.Plots;
using BarChip.View.Store;
using BarChip.View.Uc;
using BarChip.View.Utils;
using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;
using Prism.Regions;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel : BarChip.Share.Localization.LocalizedBindableBase, INavigationAware, IOperationRunHost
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
   private readonly HardwareService _hardware;
   private readonly BarChip.Flow.Export.ICsvReportExporter _csvExporter;
   private readonly ProductionResultStore _resultStore;
   private readonly INotificationService _notifications;
   private readonly ProductionRunCoordinator _runCoordinator;
   private readonly OperationRoundCurveStore _roundCurves = new();
   private OperationBarViewModel? _manualPreviewBar;
   private readonly List<OperationResultRowViewModel> _records = [];
   private bool _suppressChipCurveApply;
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
   private const double DefaultDockHeight = 216;
   private const int RecordsDockPage = 0;
   private const int MagazineDockPage = 1;
   private GridLength _dockHeight = new(DefaultDockHeight);
   private GridLength _expandedDockHeight = new(DefaultDockHeight);
   private readonly HashSet<HardwareRuntime> _deviceStates = [];

   /// <summary>
   /// 初始化 OperationViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="execution">生产流程执行器工厂。</param>
   /// <param name="hardware">硬件访问服务。</param>
   /// <param name="csvExporter">CSV 报告服务。</param>
   /// <param name="lineMaterial">整线物料控制器绑定服务。</param>
   /// <param name="notifications">消息提示服务。</param>
   public OperationViewModel(AppContext context, IOperationExecutionFactory execution, HardwareService hardware,
      BarChip.Flow.Export.ICsvReportExporter csvExporter, ProductionResultStore resultStore, LineMaterialService lineMaterial,
      INotificationService notifications)
   {
      _context = context; _hardware = hardware; _csvExporter = csvExporter;
      _resultStore = resultStore;
      _notifications = notifications;
      _runCoordinator = new ProductionRunCoordinator(context, execution, lineMaterial, resultStore, this);
      DockPage = RecordsDockPage;
      WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), OnPermissionChanged);
      WeakEventManager<DataStorageSettingsStore, DataStorageSettingsChangedEventArgs>.AddHandler(
         context.DataStorage, nameof(DataStorageSettingsStore.SettingsSaved), OnDataStorageSettingsSaved);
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
      WeakEventManager<AppContext, EventArgs>.AddHandler(context, nameof(context.StationParticipationChanged), OnStationParticipationChanged);
      WeakEventManager<AppContext, EventArgs>.AddHandler(context, nameof(context.SavedChipsPerBarChanged), OnSavedChipsPerBarChanged);
      WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(context,
         nameof(context.ActiveModelChanged), (_, args) =>
         {
            if (_dispatcher.CheckAccess()) OnActiveModelChanged(args);
            else _dispatcher.BeginInvoke(new Action(() => OnActiveModelChanged(args)));
         });
      _dispatcher.ShutdownStarted += (_, _) =>
      {
         _todayTimer?.Stop();
         _runCoordinator.Shutdown();
      };
   }

   /// <summary>
   /// 工位集合。
   /// </summary>
   public OperationCollection<OperationStationViewModel> Stations { get; } = [];
   /// <summary>
   /// Bar 记录集合。
   /// </summary>
   public OperationCollection<OperationBarViewModel> Bars { get; } = [];
   /// <summary>
   /// 测试结果集合。
   /// </summary>
   public ObservableCollection<OperationResultRowViewModel> Results { get; } = [];
   /// <summary>当前型号的可见记录列，顺序与列设置一致。</summary>
   public IReadOnlyList<OperationResultDisplayColumn> ResultColumns
   {
      get;
      private set => SetProperty(ref field, value);
   } = [];
   /// <summary>
   /// 运行日志集合。
   /// </summary>
   public ObservableCollection<OperationLog> Logs { get; } = [];
   /// <summary>
   /// 图表集合。
   /// </summary>
   public OperationCollection<OperationChartViewModel> Charts { get; } = [];
   /// <summary>
   /// 图表行集合。
   /// </summary>
   public OperationCollection<OperationChartRowViewModel> ChartRows { get; } = [];
   /// <summary>
   /// 可选运行模式。
   /// </summary>
   public IReadOnlyList<OperationModeItem> Modes => OperationModes.All;
   /// <summary>可选下料方式，显示名称由语言资源提供。</summary>
   public IReadOnlyList<OperationUnloadMethod> UnloadMethods { get; } = Enum.GetValues<OperationUnloadMethod>();
   /// <summary>
   /// 可参与对比的曲线类型。
   /// </summary>
   private IEnumerable<Models.PlotTypeDefinition> ComparisonTypes => Stations.SelectMany(s => s.PlotTypes.GetAll())
      .Where(t => t is { ComparisonEnabled: true, ActionIds.Length: > 0 }).GroupBy(t => t.ConfigId).Select(g => g.First());
   /// <summary>
   /// 可用对比类别。
   /// </summary>
   public string[] ComparisonKinds => [.. ComparisonTypes.Select(t => t.ConfigId)];
   /// <summary>
   /// 可选择的对比类型。
   /// </summary>
   public IReadOnlyList<PlotChoice<string>> ComparisonChoices =>
   [
      .. ComparisonTypes
         .Select(t => new PlotChoice<string>(t.ConfigId, t.Name))
   ];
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
   public bool IsBusy => _runCoordinator.IsBusy;
   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   public bool CanEdit => !IsBusy && IsReady && !_savingSettings && !_switchingModel;
   /// <summary>
   /// 是否允许选择待测 Bar。
   /// </summary>
   // 料盒选择可在任务运行期间调整，已启动的任务使用固定范围。
   public bool CanSelectBars => IsReady && !_savingSettings && !_switchingModel;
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
   /// 料盒列数。
   /// </summary>
   public int BoxColumns { get; private set => SetProperty(ref field, value); } = 2;
   /// <summary>
   /// 料盒行数。
   /// </summary>
   public int BoxRows { get; private set => SetProperty(ref field, value); } = 17;
   /// <summary>
   /// 底部面板是否展开。
   /// </summary>
   public bool IsDockExpanded
   {
      get => _isDockExpanded;
      set
      {
         if (_isDockExpanded == value) return;
         if (!value && !_isDockMaximized && !IsMagazineExpanded && DockHeight is { IsAbsolute: true, Value: > 38 })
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
         if (value is { IsAbsolute: true, Value: > 38 } && IsDockExpanded && !IsDockMaximized && !IsMagazineExpanded)
            _expandedDockHeight = value;
      }
   }
   /// <summary>
   /// 料盒面板是否展开。
   /// </summary>
   public bool IsMagazineExpanded { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 底部停靠面板的内容。紧凑布局仍可在记录与料盒之间切换。
   /// </summary>
   public int DockPage { get; private set => SetProperty(ref field, AuthorizedTab(value, ["Results", "Magazine"])); }

   /// <summary>只有同时具备两项权限时，紧凑布局才显示内容切换按钮。</summary>
   public bool CanSwitchDockContent => PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Results")
       && PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Magazine");

   [RelayCommand(CanExecute = nameof(CanSwitchDockContent))]
   private void ToggleDockContent() => DockPage = DockPage == MagazineDockPage ? RecordsDockPage : MagazineDockPage;

   /// <summary>切回宽屏时，从独立侧栏访问料盒，底部返回测试记录。</summary>
   internal void RestoreWideDock()
   {
      if (IsMagazineExpanded) ToggleMagazine();
      if (DockPage == MagazineDockPage) DockPage = RecordsDockPage;
   }
   /// <summary>
   /// 槽位范围输入。
   /// </summary>
   public string SlotInput
   {
      get;
      set
      {
         if (!SetProperty(ref field, value) || !IsSpecifiedSelection) return;
         ApplyMagazineSelectionScope();
         NotifyState();
      }
   } = "";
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
         _notifications.Warning(Language.LangService.Instance.TranslateMessage(value), waitTime: 5);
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
         var hadManualPreview = _manualPreviewBar is not null;
         _manualPreviewBar = null;
         var previousChip = SelectedChip;
         SelectedChip = value?.Chips.FirstOrDefault();
         if (!_suppressChipCurveApply && ReferenceEquals(previousChip, SelectedChip))
            ApplySelectedChipCurves();
         if (hadManualPreview) RaisePropertyChanged(nameof(ChipDisplayBar));
         RaisePropertyChanged(nameof(DetailTitle));
      }
   }
   /// <summary>当前 Chip 条和曲线预览对应的 Bar。</summary>
   public OperationBarViewModel? ChipDisplayBar => _manualPreviewBar ?? SelectedBar;
   /// <summary>
   /// 当前选中的芯片记录。
   /// </summary>
   public OperationChipViewModel? SelectedChip
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         if (!_suppressChipCurveApply) ApplySelectedChipCurves();
      }
   }
   /// <summary>
   /// 详情页签。
   /// </summary>
   public int DetailTab { get; set { if (SetProperty(ref field, AuthorizedTab(value, ["Stations", "Comparison"]))) { RefreshCharts(); RaisePropertyChanged(nameof(DetailTitle)); } } }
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
      if (!PermissionSession.Current.CanAccess(ResultPermission)) _openResultComparison?.Close();
      DetailTab = DetailTab; DockPage = DockPage; RefreshCharts(); NotifyState(); ExportCommand.NotifyCanExecuteChanged();
      RaisePropertyChanged(nameof(CanSwitchDockContent));
      ToggleDockContentCommand.NotifyCanExecuteChanged();
      RaisePropertyChanged(nameof(CanEditRetention));
      SaveRetentionDaysCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 详情标题。
   /// </summary>
   [Language.LocalizedProperty] public string DetailTitle => DetailTab == 1 ? Language.LangService.Instance.GetValue("UiChartComparison") : SelectedStation?.Name ?? Language.LangService.Instance.GetValue("CsvTemplateStation");
   /// <summary>
   /// 当前对比类别。
   /// </summary>
   public string ComparisonKind { get; set { if (SetProperty(ref field, value)) RefreshCharts(); } } = "";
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
   public bool IsYieldOpen
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         if (!value)
         {
            IsYieldRetentionOpen = false;
            return;
         }

         var today = DateTime.Today;
         RangeStart = today;
         RangeEnd = today.AddDays(1).AddSeconds(-1);
         if (!_retentionLoaded) _ = LoadRetentionDaysAsync();
         _ = QueryRangeSummaryAsync();
      }
   }
   /// <summary>
   /// 可选择的良率图表模式。
   /// </summary>
   public string[] YieldChartModes { get; } = ["环形图", "柱状图"];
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
      ? Language.LangService.Instance.Format("UiSharedRange0BarsPendingHere1", Bars.Count(IsBarIncludedInSelection), SelectedStation?.PendingCount ?? 0)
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
      foreach (var bar in Bars.Concat(new[] { SelectedBar, _manualPreviewBar }.OfType<OperationBarViewModel>()).Distinct())
      { bar.DisplayStationId = SelectedStation?.Id; bar.RefreshTotals(); }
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
         await Task.WhenAll(
            _context.InitParam,
            _resultPaletteInitialization ??= LoadResultPaletteAsync(),
            _manualDebugPreferencesInitialization ??= LoadManualDebugPreferencesAsync());
         if (!_active || version != _loadVersion) return;
         OperationStartupMetrics.Mark("configuration-ready");
         // 启动会恢复上次使用的型号，但不会触发手动切换事件；主动刷新已绑定的型号名称。
         RaisePropertyChanged(nameof(ActiveModelName));
         Settings = _context.Condition!.OperationCondition;
         Settings.IsLocked = true;
         if (!_initialized)
         {
            var type = Settings.MagazineTypes.Single(t => t.Id == Settings.SelectedMagazineTypeId);
            var mode = Settings.Mode; var box = $"{_boxSequence + 1:000}";
            var source = _context.EnabledStations.ToArray();
            var chipCount = _context.SavedChipsPerBar;
            var prepared = await Task.Run(() => (Bars: PrepareMagazine(type, chipCount, mode, box),
               Stations: source.Select(s => new OperationStationViewModel(s, this)).ToArray()));
            if (!_active || version != _loadVersion) return;
            PropertyChangedEventManager.RemoveHandler(Settings, OnSettingsChanged, "");
            PropertyChangedEventManager.AddHandler(Settings, OnSettingsChanged, "");
            Stations.Replace(prepared.Stations);
            PublishMagazine(type, chipCount == _context.SavedChipsPerBar ? prepared.Bars
               : PrepareMagazine(type, _context.SavedChipsPerBar, mode, box));
            OperationStartupMetrics.Mark("stations-magazine-published");
         }
         if (!IsBusy) SynchronizeStations(_configurationPending);
         _initialized = true; IsLoading = false;
         RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
         if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
         RaisePropertyChanged(nameof(IsReady)); 
         NotifyState();
         OperationStartupMetrics.Mark("dashboard-ready");
         // 统计是展示数据。先让工作区布局和绘制，再启动首次查询。
         _ = _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(StartTodaySummaryUpdates));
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
      ApplyMagazineSelectionScope();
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
      var enabled = _context.EnabledStations.ToArray();
      foreach (var removed in Stations.Where(s => !enabled.Contains(s.Model)).ToArray())
      {
         removed.Temperature.Dispose();
         Stations.Remove(removed);
         if (_spectralSources.Remove(removed.Id, out var previous)) CollectionChangedEventManager.RemoveHandler(previous, SpectralChanged);
      }
      for (var i = 0; i < enabled.Length; i++)
      {
         var station = Stations.FirstOrDefault(s => ReferenceEquals(s.Model, enabled[i]));
         if (station is null) { station = new(enabled[i], this); Stations.Insert(i, station); }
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
      UpdateStationChartMinimumWidth();
      SynchronizeResultFields(source);
      RaisePropertyChanged(nameof(ComparisonKinds)); RaisePropertyChanged(nameof(ComparisonChoices));
      if (!ComparisonKinds.Contains(ComparisonKind)) ComparisonKind = ComparisonKinds.FirstOrDefault() ?? "";
      RaisePropertyChanged(nameof(DetailTitle));
      UpdateDevices(); NotifyState();
      if (IsBusy) RefreshCharts(); else ApplySelectedChipCurves();
   }
   /// <summary>
   /// 在工位集合变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void StationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
   { if (_active && _initialized) SynchronizeStations(); else _configurationPending = true; }

   private void OnStationParticipationChanged(object? sender, EventArgs e)
   {
      _runCoordinator.DisposeSignalSession();
      if (_active && _initialized) SynchronizeStations(); else _configurationPending = true;
   }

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
         if (_hardware.StationDevices.FirstOrDefault(d => d.Id == id) is not { } device) return "—";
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
         return $"{device.StationDisplayName} · {status}";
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
   /// 清除当前选择。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSelectBars))]
   private void ClearSelection()
   {
      if (!CanSelectBars) return;
      _magazineSelectionScope = MagazineSelectionScope.Box;
      foreach (var bar in Bars.Where(bar => bar.IsLoaded)) bar.IsSelected = false;
      SlotSelectionError = "";
      NotifyState();
   }
   /// <summary>
   /// 选择料盒。
   /// </summary>
   /// <param name="selection">当前选择。</param>
   [RelayCommand]
   private void SelectMagazine(MagazineSelection? selection)
   {
      if (selection is null) return;
      if (selection.Mode == MagazineSelectionMode.Browse || !CanBoxSelectMagazine)
      { InspectBar(selection.FocusBar ?? selection.Bars.FirstOrDefault()); return; }
      if (selection.Mode == MagazineSelectionMode.Replace) foreach (var bar in Bars.Where(bar => bar.IsLoaded)) bar.IsSelected = false;
      foreach (var b in selection.Bars.Where(bar => bar.IsLoaded))
         b.IsSelected = selection.Mode == MagazineSelectionMode.Toggle ? !b.IsSelected : selection.Mode != MagazineSelectionMode.Remove;
      // 选择待测范围时也更新芯片条。
      InspectBar(selection.FocusBar ?? selection.Bars.FirstOrDefault());
      NotifyState();
   }
   /// <summary>
   /// 选择工位。
   /// </summary>
   /// <param name="station">工位。</param>
   [RelayCommand]
   private void SelectStation(OperationStationViewModel? station) { SelectedStation = station; DetailTab = 0; RefreshCharts(); }
   /// <summary>
   /// 显示指定 Bar 的测试结果。
   /// </summary>
   /// <param name="bar">Bar 记录。</param>
   [RelayCommand]
   private void InspectBar(OperationBarViewModel? bar)
   {
      if (bar is null || !bar.IsLoaded) return;
      // 查看料盒只更新 Chip 身份，不再切换页签或改变当前工位。
      SelectedBar = bar;
   }

   /// <summary>
   /// 点击芯片按钮查看该芯片在当轮测试中的所有工位曲线（重复点击当前芯片也刷新）。
   /// </summary>
   [RelayCommand]
   private void InspectChip(OperationChipViewModel? chip)
   {
      if (chip is null) return;
      if (!ReferenceEquals(SelectedChip, chip))
      {
         SelectedChip = chip;
         return;
      }
      ApplySelectedChipCurves();
   }

   internal void SelectBarChip(OperationBarViewModel? bar, int chipNumber)
   {
      if (bar is null || !Bars.Contains(bar))
      {
         ApplySelectedChipCurves();
         return;
      }
      _suppressChipCurveApply = true;
      try
      {
         SelectedBar = bar;
         SelectedChip = chipNumber >= 1 && chipNumber <= bar.Chips.Count
            ? bar.Chips[chipNumber - 1]
            : bar.Chips.FirstOrDefault();
      }
      finally { _suppressChipCurveApply = false; }
      ApplySelectedChipCurves();
   }

   /// <summary>将所选 Bar/Chip 的当轮缓存曲线应用到未处于实时采集中的工位图表。</summary>
   private void ApplySelectedChipCurves()
   {
      foreach (var station in Stations)
      {
         if (IsStationActivelyRunning(station.Id)) continue;
         var bar = ChipDisplayBar;
         if (bar is not null && SelectedChip is { } chip)
         {
            _roundCurves.TryGet(bar.Id, chip.Number, station.Id, out var snapshot);
            station.DisplayChipSnapshot(snapshot, bar.Id, chip.Number);
         }
         else
         {
            station.DisplayChipSnapshot(null, Guid.Empty, 0);
         }
      }
      RefreshCharts();
   }

   private bool IsStationActivelyRunning(Guid stationId)
      => _runCoordinator.IsStationRunning(stationId) || (IsBusy && !IsIndependent);
   /// <summary>
   /// 显示指定工位阶段的测试结果。
   /// </summary>
   /// <param name="stage">当前工位阶段。</param>
   [RelayCommand] private void InspectStage(OperationBarStageViewModel? stage) { SelectedStation = Stations.FirstOrDefault(s => s.Id == stage?.StationId); RefreshCharts(); }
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
      if (Stations.Count(s => s.IsPinned) >= 2) DetailTab = 1;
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
      if (DockHeight is { IsAbsolute: true, Value: > 38 }) _expandedDockHeight = DockHeight;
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
      DockPage = MagazineDockPage;
   }
   /// <summary>
   /// 刷新图表集合。
   /// </summary>
   private void RefreshCharts()
   {
      if (AuthorizedTab(DetailTab, ["Stations", "Comparison"]) != DetailTab || DetailTab < 0)
      { UpdateCharts([]); return; }
      var next = new List<OperationChartViewModel>();
      if (DetailTab == 0)
      {
         RebuildStationChartRows();
         UpdateCharts([.. Stations.SelectMany(s => s.Charts)]);
         return;
      }
      if (DetailTab == 1)
      {
         foreach (var s in Stations.Where(s => s.IsPinned))
            foreach (var c in s.Charts.Where(c => c.ComparisonEnabled && c.PlotConfigId == ComparisonKind))
               next.Add(c.CopyForStation($"{s.Id}:{c.Key}", s.Name, s.LabelColor));
         UpdateCharts(next);
         return;
      }
   }
   /// <summary>
   /// 更新图表集合。
   /// </summary>
   /// <param name="next">准备替换的新内容。</param>
   private void UpdateCharts(IReadOnlyList<OperationChartViewModel> next)
   {
      if (DetailTab == 0 && Charts.SequenceEqual(next))
      {
         if (ExpandedChart is not null && !CanExpandChart(ExpandedChart)) CloseChart();
         return;
      }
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
      if (ExpandedChart is not null && !CanExpandChart(ExpandedChart)) CloseChart();
   }
   /// <summary>
   /// 取得当前工位范围内的测试记录。
   /// </summary>
   /// <returns>符合当前筛选条件的测试记录集合。</returns>
   private IEnumerable<OperationResultRowViewModel> FilteredRecords() =>
      ResultStationId is { } stationId ? _records.Where(row => row.StationId == stationId) : [];
   /// <summary>
   /// 刷新测试结果集合。
   /// </summary>
   private void RefreshResults()
   {
      var rows = FilteredRecords().Reverse().Take(200).ToArray();
      // 新测量只在顶部插入，保留操作员选中的原记录，直到它离开当前工位或滚动缓存。
      var retained = rows.ToHashSet();
      for (var i = Results.Count - 1; i >= 0; i--)
         if (!retained.Contains(Results[i])) Results.RemoveAt(i);
      for (var i = 0; i < rows.Length; i++)
         if (i == Results.Count || !ReferenceEquals(Results[i], rows[i])) Results.Insert(i, rows[i]);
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
      var rows = FilteredRecords().ToArray();
      var columns = rows.SelectMany(row => row.Columns).DistinctBy(column => column.Key).ToArray();
      // 公共身份列沿用本地化标题，实际结果列按当前行的测量点展开。
      var fixedHeaders = Language.LangService.Instance.GetValue("UiTimeMagazineSlotBarBarIDChipStationStation").Split(',');
      var headers = fixedHeaders.Concat(columns.Select(column => column.Header));
      var lines = new List<string> { string.Join(",", headers.Select(Cell)) };
      lines.AddRange(rows.Select(r => string.Join(",", new object?[] { r.Time.ToString("O"), r.Box,
         r.SlotNumber, r.BarName, r.BarId, r.ChipNumber, r.StationName, r.StationId,
         r.Mode == OperationMode.Sequential ? Language.LangService.Instance.GetValue("UiSequentialTesting") : Language.LangService.Instance.GetValue("UiIndependentTesting"), r.Verdict,
         r.Product, r.Batch, r.Wafer,
         Newtonsoft.Json.JsonConvert.SerializeObject(r.Grades, new Newtonsoft.Json.Converters.StringEnumConverter()),
         Newtonsoft.Json.JsonConvert.SerializeObject(r.Qualification, new Newtonsoft.Json.Converters.StringEnumConverter()) }
         .Concat(columns.Select(column => r.Value(column.Key))).Select(Cell))));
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
      foreach (var property in new[] { nameof(CanEdit), nameof(CanSelectBars), nameof(CanSpecifySlots), nameof(CanBoxSelectMagazine),
         nameof(IsAllSelection), nameof(IsSpecifiedSelection), nameof(IsBoxSelection), nameof(HasValidMagazineSelection), nameof(IsBusy), nameof(IsIndependent),
         nameof(CompletedBars), nameof(CompletedChips), nameof(Yield), nameof(OkChips), nameof(NgChips), nameof(HasYieldData),
         nameof(RecordCount), nameof(ControlScope), nameof(StartHint), nameof(BarMetricTitle), nameof(ChipMetricTitle),
         nameof(YieldMetricTitle), nameof(YieldTitle), nameof(MagazineStatusScope) }) RaisePropertyChanged(property);
      RaisePropertyChanged(nameof(CanOpenModels));
      OpenModelDialogCommand.NotifyCanExecuteChanged();
      OpenResultColumnsCommand.NotifyCanExecuteChanged();
      OpenResultComparisonCommand.NotifyCanExecuteChanged();
      if (Settings is not null) Settings.IsLocked = IsBusy || _savingSettings || _switchingModel || !IsReady;
      foreach (var s in Stations)
      {
         var pending = IsIndependent ? PendingBars(s).ToArray() : Array.Empty<OperationBarViewModel>();
         s.PendingCount = pending.Length;
         s.PendingBars = string.Join(Environment.NewLine, pending.Select(b => Language.LangService.Instance.Format("UiSlot01", b.SlotLabel, b.Name)));
         s.RefreshCommands();
      }
      RaisePropertyChanged(nameof(FlowSummary));
      ClearSelectionCommand.NotifyCanExecuteChanged(); OpenSettingsCommand.NotifyCanExecuteChanged();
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
      CloseYield();
      CloseMagazineSettings();
      _active = false; _loadVersion++;
      if (!_initialized) _initialization = null;
   }
}
