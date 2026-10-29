using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using BarChip.View.Constant;
using BarChip.View.Profiles;
using BarChip.View.Views;
using BarChip.PermissionControl;
using System.Windows;

namespace BarChip.View.ViewModels;

/// <summary>
/// 系统配置
/// </summary>
/// <param name="moduleLoader">按需模块加载器。</param>
/// <param name="manager">Prism 区域管理器。</param>
public partial class SystemSettingViewModel(OnDemandModuleLoader moduleLoader,IRegionManager manager) : BindableBase, INavigationAware
{
   private bool _subscribed;
   private string? _requestedPage;
   private Guid? _stationId;
   public bool HasStationContext { get; private set => SetProperty(ref field, value); }

   /// <summary>
   /// 在页面加载后初始化内容和导航。
   /// </summary>
   [RelayCommand]
   private void Loaded()
   {
      if (!_subscribed) { WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged); _subscribed = true; }
      RegionManager.UpdateRegions();
      if (_requestedPage is { } page) { _requestedPage = null; NavigateSystemRegion(page); }
      RefreshNavigation();
   }
   /// <summary>
   /// 在页面卸载时清理订阅和临时状态。
   /// </summary>
   [RelayCommand]
   private void Unloaded()
   {
      WeakEventManager<PermissionSession, EventArgs>.RemoveHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
      _subscribed = false;
   }
   /// <summary>
   /// 当前页面。
   /// </summary>
   public string? CurrentView { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 在权限变化后刷新可见内容和命令状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void AccessChanged(object? sender, EventArgs e) => RefreshNavigation();
   /// <summary>
   /// 刷新导航目标。
   /// </summary>
   private void RefreshNavigation()
   {
      if (!manager.Regions.ContainsRegionWithName(RegionConstant.SystemSetting)) return;
      if (CurrentView is not null && PermissionSession.Current.CanNavigate(CurrentView)) return;
      var region = manager.Regions[RegionConstant.SystemSetting];
      foreach (var view in region.ActiveViews.ToArray()) region.Deactivate(view);
      region.NavigationService.Journal.Clear();
      var first = ApplicationPermissions.Groups.First(group => group.Code == ApplicationPermissions.Settings).Pages
         .FirstOrDefault(p => p.View is not null && PermissionSession.Current.CanAccess(p.Code));
      CurrentView = null;
      if (first?.View is { } target) NavigateSystemRegion(target);
   }

   /// <summary>
   /// 导航到当前有权限访问的系统设置页面。
   /// </summary>
   /// <param name="viewName">Prism 导航页面名称。</param>
   [RelayCommand]
   private void NavigateSystemRegion(string viewName)
   {
      if(string.IsNullOrEmpty(viewName))
         return;
      if (!PermissionSession.Current.CanNavigate(viewName)) return;
      CurrentView = viewName;
      moduleLoader.Load(PrismModuleNames.SystemNavigationModule);

      manager.RequestNavigate(RegionConstant.SystemSetting,viewName, _ =>
      {

      });
   }

   [RelayCommand]
   private void OpenStationConfiguration()
   {
      if (!PermissionSession.Current.CanNavigate(nameof(StationConfigurationView))) return;
      var parameters = _stationId is { } id ? StationNavigation.For(id) : new NavigationParameters();
      manager.RequestNavigate(RegionConstant.MainRegion, nameof(StationConfigurationView), parameters);
   }

   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      _requestedPage = navigationContext.Parameters.TryGetValue<string>("SettingsPage", out var page) ? page : null;
      _stationId = navigationContext.Parameters.TryGetValue<Guid>("StationId", out var id) ? id : null;
      HasStationContext = navigationContext.Parameters.TryGetValue<bool>("ReturnToStation", out var value) && value;
   }
   public void OnNavigatedFrom(NavigationContext navigationContext) { }
}
