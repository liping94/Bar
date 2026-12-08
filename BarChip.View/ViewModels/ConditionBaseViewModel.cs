using System.Windows;
using BarChip.PermissionControl;
using BarChip.View.Constant;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 根据测试参数页传入的工位和视图，加载工位子页。
/// </summary>
public partial class ConditionBaseViewModel : BindableBase, INavigationAware
{
   internal const string StationPageParameter = "StationPage";

   private readonly AppContext _context;
   private readonly IRegionManager _manager;
   private IRegion? _childRegion;
   private Guid? _stationId;
   private bool _active;
   private bool _pendingNavigation;
   private bool _configurationEntry;
   private string? _targetView;
   private string? _navigationError;

   /// <summary>
   /// 初始化 ConditionBaseViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="manager">Prism 区域管理器。</param>
   /// <param name="workspace">测试参数页共享的工位选择和保存状态。</param>
   public ConditionBaseViewModel(AppContext context, IRegionManager manager, TestSettingViewModel workspace)
   {
      _context = context;
      _manager = manager;
      Workspace = workspace;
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

   public TestSettingViewModel Workspace { get; }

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
         navigationContext.Parameters.TryGetValue<string>(StationPageParameter, out _targetView);
         _active = true;
         NavigationError = null;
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
   /// 导航到指定工位的参数视图。
   /// </summary>
   private void NavigateCurrentPage()
   {
      if (!_active || !_pendingNavigation)
         return;
      if (!_manager.Regions.ContainsRegionWithName(RegionConstant.ConditionRegion))
         return;
      _childRegion = _manager.Regions[RegionConstant.ConditionRegion];
      _pendingNavigation = false;
      if (_stationId is not Guid id || string.IsNullOrEmpty(_targetView))
      {
         ClearVisiblePage();
         return;
      }

      if (!PermissionSession.Current.CanNavigate(_targetView))
      {
         ClearVisiblePage(); NavigationError = Language.LangService.Instance.GetValue("UiYourAccountCannotAccessThisTab"); return;
      }
      _manager.RequestNavigate(RegionConstant.ConditionRegion, _targetView, result =>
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

   private void OnAccessChanged(object? sender, EventArgs e) => _childRegion?.NavigationService.Journal.Clear();
}
