using System.Collections.ObjectModel;
using System.Windows;
using BarChip.PermissionControl;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 工位子页的导航容器，切换工位时保留当前页签。
/// </summary>
public partial class ConditionBaseViewModel : BindableBase, INavigationAware
{
   private readonly AppContext _context;
   private readonly IRegionManager _manager;
   private readonly OnDemandModuleLoader _modules;
   private IRegion? _childRegion;
   private Guid? _stationId;
   private bool _active;
   private bool _pendingNavigation;
   private bool _configurationEntry;
   private ConditionPageItem? _currentPage;
   private string? _navigationError;

   /// <summary>
   /// 初始化 ConditionBaseViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="manager">Prism 区域管理器。</param>
   /// <param name="modules">模块集合。</param>
   public ConditionBaseViewModel(AppContext context, IRegionManager manager, OnDemandModuleLoader modules)
   {
      _context = context;
      _manager = manager;
      _modules = modules;
      WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), OnAccessChanged);
      WeakEventManager<AppContext, StationRemovedEventArgs>.AddHandler(
         context, nameof(context.StationRemoved), OnStationRemoved);
      WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(
         context, nameof(context.ActiveModelChanged), (_, _) =>
         {
            if (_stationId is { } id && context.Condition?.StationConditions.All(s => s.Id != id) == true)
            {
               _stationId = null;
               _pendingNavigation = false;
               _childRegion?.NavigationService.Journal.Clear();
               ClearVisiblePage();
            }
         });
   }

   /// <summary>
   /// 条目集合。
   /// </summary>
   public ObservableCollection<ConditionPageItem> Items { get; } = [
      new() { Title = "TsvMenuTest", NavigateView = "TestConditionView" },
      new() { Title = "TsvMenuMetering", NavigateView = "MeteringConditionView" },
      new() { Title = "TsvMenuSpectral", NavigateView = "SpectralConditionView" },
      new() { Title = "TsvMenuDivergence", NavigateView = nameof(Views.DivergenceConditionView) },
      new() { Title = "TsvMenuEa", NavigateView = "EaConditionView" },
      new() { Title = "TsvMenuSoa", NavigateView = nameof(Views.SoaConditionView) },
      new() { Title = "TsvMenuIrVr", NavigateView = nameof(Views.IrVrConditionView) },
      new() { Title = "TsvMenuTemperature", NavigateView = "TemperatureView" },
      new() { Title = "TsvMenuQualification", NavigateView = "QualificationView" },
      new() { Title = "TsvMenuClassification", NavigateView = "ClassificationView" },
      new() { Title = "TsvMenuCurvilinear", NavigateView = "CurvilinearView" }
   ];

   /// <summary>
   /// 当前页面。
   /// </summary>
   public ConditionPageItem? CurrentPage
   {
      get => _currentPage;
      set
      {
         if (SetProperty(ref _currentPage, value))
         {
            _pendingNavigation = true;
            NavigateCurrentPage();
         }
      }
   }

   /// <summary>
   /// 导航目标错误信息。
   /// </summary>
   public string? NavigationError
   {
      get => _navigationError;
      private set => SetProperty(ref _navigationError, value);
   }

   /// <summary>
   /// 接收导航参数并刷新当前页面的数据。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      try
      {
         _stationId = StationNavigation.Resolve(_context, navigationContext.Parameters).Id;
         _configurationEntry = StationNavigation.IsConfigurationEntry(navigationContext.Parameters);
         _active = true;
         NavigationError = null;
         RefreshPages();
         if (_currentPage is null)
         {
            _currentPage = Items.FirstOrDefault();
            RaisePropertyChanged(nameof(CurrentPage));
         }
         _pendingNavigation = true;
         NavigateCurrentPage();
      }
      catch (Exception ex)
      {
         _stationId = null;
         _pendingNavigation = false;
         ClearVisiblePage();
         NavigationError = Language.LangService.Instance.Format("UiNavigationFailed0", Language.LangService.Instance.TranslateMessage(ex.Message));
         throw;
      }
   }

   /// <summary>
   /// 判断当前页面实例能否复用于本次导航。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   /// <returns>当前页面实例能否复用于本次导航的判断结果。</returns>
   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   /// <summary>
   /// 处理离开页面时的状态保存和清理。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   public void OnNavigatedFrom(NavigationContext navigationContext) => _active = false;

   /// <summary>
   /// 在页面加载后初始化内容和导航。
   /// </summary>
   [RelayCommand]
   private void Loaded()
   {
      // 首次 OnNavigatedTo 可能早于嵌套区域注册；Loaded 补做这一次导航。
      RegionManager.UpdateRegions();
      NavigateCurrentPage();
   }

   /// <summary>
   /// 导航到当前工位已选中的条件页签。
   /// </summary>
   private void NavigateCurrentPage()
   {
      if (!_active || !_pendingNavigation)
         return;
      if (!_manager.Regions.ContainsRegionWithName(RegionConstant.ConditionRegion))
         return;
      _childRegion = _manager.Regions[RegionConstant.ConditionRegion];
      if (_stationId is not Guid id || string.IsNullOrEmpty(CurrentPage?.NavigateView))
      {
         ClearVisiblePage();
         return;
      }

      _pendingNavigation = false;
      if (!PermissionSession.Current.CanNavigate(CurrentPage.NavigateView))
      {
         ClearVisiblePage(); NavigationError = Language.LangService.Instance.GetValue("UiYourAccountCannotAccessThisTab"); return;
      }
      if (CurrentPage.NavigateView == nameof(Views.FlowConfigurationView)) _modules.Load(PrismModuleNames.FlowRuntimeModule);
      _manager.RequestNavigate(RegionConstant.ConditionRegion, CurrentPage.NavigateView, result =>
      {
         NavigationError = result.Result == true ? null : Language.LangService.Instance.Format("UiNavigationFailed0", result.Error?.Message ?? Language.LangService.Instance.GetValue("UiCannotOpenTheStationPage"));
         if (result.Result != true)
            ClearVisiblePage();
      }, StationNavigation.For(id, _configurationEntry));
   }

   /// <summary>
   /// 清除当前显示的页面。
   /// </summary>
   private void ClearVisiblePage()
   {
      if (_childRegion is null)
         return;
      foreach (var view in _childRegion.ActiveViews.ToArray())
      {
         if (view is FrameworkElement { DataContext: StationPageViewModel page } && page.Station is { } station)
            page.ClearStation(station.Id);
         _childRegion.Deactivate(view);
      }
   }

   /// <summary>
   /// 在工位删除后清理相关选择和页面状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnStationRemoved(object? sender, StationRemovedEventArgs args)
   {
      // 保存区域引用，容器暂时离开可视树时也能清理导航历史。
      _childRegion?.NavigationService.Journal.Clear();
      if (_stationId != args.StationId)
         return;
      _stationId = null;
      _pendingNavigation = false;
      ClearVisiblePage();
   }

   /// <summary>
   /// 刷新可导航页面集合。
   /// </summary>
   private void RefreshPages()
   {
      var previous = _currentPage?.NavigateView;
      Items.Clear();
      foreach (var page in ApplicationPermissions.Leaves(ApplicationPermissions.StationParameters)
         .Where(p => p.View != nameof(Views.FlowConfigurationView) && PermissionSession.Current.CanAccess(p.Code)))
         Items.Add(new ConditionPageItem { Title = page.Name, NavigateView = page.View });
      _currentPage = Items.FirstOrDefault(p => p.NavigateView == previous) ?? Items.FirstOrDefault();
      RaisePropertyChanged(nameof(CurrentPage)); _pendingNavigation = true;
   }
   /// <summary>
   /// 在权限变化后刷新可见内容和命令状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnAccessChanged(object? sender, EventArgs e)
   {
      RefreshPages(); _childRegion?.NavigationService.Journal.Clear();
      if (_active) NavigateCurrentPage();
   }
}
