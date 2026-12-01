using BarChip.View.Services.Appearance;
using ThemeMode = BarChip.View.Services.Appearance.ThemeMode;
using BarChip.View.Services.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Language.Models;
using BarChip.PermissionControl.ViewModels;
using BarChip.PermissionControl.Views;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Ioc;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using BarChip.View.Constant;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Utils;
using BarChip.View.Views;
using HandyControl.Controls;
using HandyControl.Data;
using AppContext = BarChip.View.Store.AppContext;
using Dialog = HandyControl.Controls.Dialog;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 HomePageViewModel 实例。
/// </summary>
/// <param name="manager">Prism 区域管理器。</param>
/// <param name="moduleLoader">按需模块加载器。</param>
/// <param name="context">应用型号与测试参数上下文。</param>
/// <param name="themeService">主题切换服务。</param>
/// <param name="languagePreference">界面语言偏好服务。</param>
public partial class HomePageViewModel(
    IRegionManager manager,
    OnDemandModuleLoader moduleLoader,
    AppContext context,
    ThemeService themeService,
    LanguagePreferenceService languagePreference) : BindableBase
{
   private Task? _initialization;
   private string? _navigationTarget;
   private IRegionNavigationService? _mainNavigation;
   private List<MenuInfo> _allMenus = new();
   /// <summary>
   /// 当前用户是否没有可访问菜单。
   /// </summary>
   public bool HasNoAuthorizedMenus => MenuInfos?.Count == 0;
   /// <summary>
   /// 主题。
   /// </summary>
   public ThemeService Theme { get; } = themeService;

   /// <summary>主题名称与语言资源键由同一个主题枚举生成。</summary>
   public IReadOnlyList<ThemeOption> ThemeOptions { get; } = Array.AsReadOnly(
      Enum.GetValues<ThemeMode>().Select(mode => new ThemeOption(mode)).ToArray());

   public sealed record ThemeOption(ThemeMode Mode)
   {
      public string DisplayKey => $"Theme{Mode}";
   }

   /// <summary>语言菜单直接跟随当前已应用的语言。</summary>
   public LangService Language => LangService.Instance;
   public IReadOnlyList<LanguageInfo>? LanguageOptions => LanguageConst.Instance.LanguageInfos;

   /// <summary>
   /// 运行配置。
   /// </summary>
   public Conditions.OperationCondition? Operation => context.Condition?.OperationCondition;
   /// <summary>
   /// 可选运行模式。
   /// </summary>
   public IReadOnlyList<OperationModeItem> OperationModes => Enums.OperationModes.All;

   /// <summary>
   /// 当前菜单。
   /// </summary>
   public MenuInfo? CurrentMenu
   {
      get;
      set { if (SetProperty(ref field, value)) NavigateMainRegion(value); }
   }

   /// <summary>
   /// Popup是否展开
   /// </summary>
   public bool PopupOpen
   {
      get;
      set
      {
         if (SetProperty(ref field, value) && value)
         {
            LanguageOpen = false;
            ThemeOpen = false;
         }
      }
   }

   /// <summary>
   /// 语言选择展开
   /// </summary>
   public bool LanguageOpen
   {
      get;
      set
      {
         if (SetProperty(ref field, value) && value)
         {
            PopupOpen = false;
            ThemeOpen = false;
         }
      }
   }

   /// <summary>
   /// 主题菜单是否打开。
   /// </summary>
   public bool ThemeOpen
   {
      get;
      set
      {
         if (SetProperty(ref field, value) && value)
         {
            PopupOpen = false;
            LanguageOpen = false;
         }
      }
   }

   /// <summary>
   /// 关闭标题栏菜单。
   /// </summary>
   [RelayCommand]
   private void CloseHeaderMenus()
   {
      ThemeOpen = false;
      LanguageOpen = false;
      PopupOpen = false;
   }

   /// <summary>
   /// 切换界面主题并保存用户偏好。
   /// </summary>
   /// <param name="theme">主题。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private async Task ThemeSwitchAsync(ThemeMode theme)
   {
      ThemeOpen = false;
      if (!await Theme.SetThemeAsync(theme))
      {
         HandyControl.Controls.Growl.Warning(new HandyControl.Data.GrowlInfo
         {
            Message = LangService.Instance.GetValue("ThemeSaveFailed"), Token = "HomePage"
         });
      }
   }

   /// <summary>
   /// 菜单信息集合。
   /// </summary>
   public ObservableCollection<MenuInfo>? MenuInfos { get; } = [];

   /// <summary>
   /// 用户按钮点击弹出菜单操作
   /// </summary>
   /// <param name="operation">菜单操作类型 详情查看枚举UserOperation</param>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private async Task PopupItemClickAsync(UserOperation operation)
   {
      CloseHeaderMenus();
      if (operation is not (UserOperation.ChangeAccount or UserOperation.ModifyPassword)) return;
      AccountDialogViewModel? model = null;
      try
      {
         model = ContainerLocator.Container.Resolve<AccountDialogViewModel>();
         model.Initialize(operation);
         var succeeded = await Dialog.Show(new AccountDialogView { DataContext = model }, "HomePage").GetResultAsync<bool>();
         if (succeeded && operation == UserOperation.ChangeAccount)
            HandyControl.Controls.Growl.Success(new HandyControl.Data.GrowlInfo
            {
               Message = LangService.Instance.Format("UiUserSwitched0", model.CurrentName), Token = "HomePage",
               ShowDateTime = false, WaitTime = 2
            });
      }
      catch
      {
         HandyControl.Controls.Growl.Warning(new HandyControl.Data.GrowlInfo
         { Message = LangService.Instance.GetValue("UiCannotOpenAccountActionsTryAgainLater"), Token = "HomePage" });
      }
      finally { model?.ClearSensitiveData(); }
   }

   /// <summary>
   /// 切换当前界面语言并保存用户偏好。
   /// </summary>
   /// <param name="language">界面语言。</param>
   [RelayCommand]
   private async Task LanguageSwitchAsync(LanguageInfo? language)
   {
      if (language is null)
         return;
      LanguageOpen = false;
      if (!await languagePreference.SetLanguageAsync(language.Code))
      {
         HandyControl.Controls.Growl.Warning(new HandyControl.Data.GrowlInfo
         {
            Message = LangService.Instance.GetValue("LanguageSaveFailed"), Token = "HomePage"
         });
      }
   }

   /// <summary>
   /// 最小化主窗口。
   /// </summary>
   [RelayCommand]
   private void Minimize()
   {
      Application.Current.MainWindow?.WindowState = WindowState.Minimized;
   }

   /// <summary>
   /// 在运行状态变化后更新关联状态。
   /// </summary>
   [RelayCommand]
   private void StateChanged()
   {
      var window = Application.Current.MainWindow;
      window?.WindowState = window.WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
   }

   /// <summary>
   /// 关闭应用程序。
   /// </summary>
   [RelayCommand]
   private void Close()
   {
      Growl.Ask(new GrowlInfo
      {
         Message = LangService.Instance.GetValue("CloseApp"), Token = "HomePage", ActionBeforeClose =
            s =>
            {
               if (s)
                  Application.Current.MainWindow.Close();
               return true;
            },
         ConfirmStr = LangService.Instance.GetValue("TsvSure"), CancelStr = LangService.Instance.GetValue("TsvCancel")
      });
   }


   /// <summary>
   /// 在页面加载后异步初始化内容。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private Task LoadedAsync() => _initialization ??= InitializeAsync();

   /// <summary>
   /// 异步加载配置并初始化当前对象。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   private async Task InitializeAsync()
   {
      WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), OnAccessChanged);
      WeakEventManager<AppContext, EventArgs>.AddHandler(context, nameof(context.ParametersInitialized), OnParametersInitialized);
      WeakEventManager<AppContext, Store.ActiveModelChangedEventArgs>.AddHandler(context,
         nameof(context.ActiveModelChanged), (_, _) => Application.Current.Dispatcher.BeginInvoke(
            new Action(() => RaisePropertyChanged(nameof(Operation)))));
      // 菜单不依赖生产配置；先导航首页，让骨架有机会绘制。
      var menus = await ResourceLoader.LoadJsonFromResourceAsync<List<MenuInfo>>("BarChip.View.Settings.menus.json");
      if (menus?.Any() == true)
      {
         _allMenus = menus;
         RefreshAuthorizedMenus();
      }
      try { await context.InitParam; RaisePropertyChanged(nameof(Operation)); }
      catch { /* 首页负责显示配置错误与重试入口。 */ }
   }

   /// <summary>
   /// 在测试参数加载完成后刷新首页导航。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnParametersInitialized(object? sender, EventArgs e)
      => Application.Current.Dispatcher.BeginInvoke(new Action(() => RaisePropertyChanged(nameof(Operation))));

   /// <summary>
   /// 在菜单变化后更新关联状态。
   /// </summary>
   /// <param name="args">事件参数。</param>
   [RelayCommand]
   private void MenuChanged(SelectionChangedEventArgs? args)
   {
      // 事件发生时 CommandParameter 的绑定可能尚未更新，直接使用本次新增的选中项。
      var menu = args?.AddedItems.OfType<MenuInfo>().FirstOrDefault();
      if (menu is not null) CurrentMenu = menu;
   }

   /// <summary>
   /// 打开软件信息对话框。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private async Task ShowAboutUsAsync()
   {
      _ = await Dialog.Show<AboutUsView>(token: "HomePage").Initialize<AboutUsViewModel>(s => { })
          .GetResultAsync<bool>();
   }

   /// <summary>
   /// 打开用户、角色与权限配置窗口。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private async Task ShowPolicyAsync()
   {
      if (!PermissionSession.Current.CanAccess(ApplicationPermissions.Accounts)) return;
      _ = await Dialog.Show<PermissionManagementView>(token: "HomePage")
          .Initialize<UsersRolesViewModel>(_ => { }).GetResultAsync<bool>();
   }

   /// <summary>
   /// 在权限变化后刷新可见内容和命令状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnAccessChanged(object? sender, EventArgs e) => RefreshAuthorizedMenus();
   /// <summary>
   /// 刷新当前用户获准访问的菜单。
   /// </summary>
   private void RefreshAuthorizedMenus()
   {
      var previous = CurrentMenu;
      var allowed = _allMenus.Where(m => m.ViewName is not null && PermissionSession.Current.CanNavigate(m.ViewName)).ToList();
      MenuInfos!.Clear(); MenuInfos.AddRange(allowed);
      if (previous is not null && allowed.Contains(previous)) CurrentMenu = previous;
      else
      {
         _navigationTarget = null;
         if (manager.Regions.ContainsRegionWithName(RegionConstant.MainRegion))
         {
            var region = manager.Regions[RegionConstant.MainRegion];
            foreach (var view in region.ActiveViews.ToArray()) region.Deactivate(view);
            region.NavigationService.Journal.Clear();
         }
         CurrentMenu = allowed.FirstOrDefault();
      }
      RaisePropertyChanged(nameof(HasNoAuthorizedMenus));
   }

   /// <summary>
   /// 加载目标模块并导航到主内容区域。
   /// </summary>
   /// <param name="menu">菜单。</param>
   private void NavigateMainRegion(MenuInfo? menu)
   {
      // 初始化绑定或清空选择时，不使用空菜单覆盖当前选择。
      if (menu is null)
         return;

      if (string.IsNullOrEmpty(menu.ViewName))
         return;

      if (!PermissionSession.Current.CanNavigate(menu.ViewName)) return;

      if (_navigationTarget == menu.ViewName) return;
      _navigationTarget = menu.ViewName;

      // 日志查询有独立的按需模块，主导航在发起请求前先加载目标注册。
      moduleLoader.Load(menu.ViewName == nameof(LogQueryView)
         ? PrismModuleNames.LogQueryModule : PrismModuleNames.MainNavigationModule);
      if (manager.Regions.ContainsRegionWithName(RegionConstant.MainRegion))
      {
         var navigation = manager.Regions[RegionConstant.MainRegion].NavigationService;
         if (!ReferenceEquals(navigation, _mainNavigation))
         {
            if (_mainNavigation is not null) _mainNavigation.Navigated -= MainNavigated;
            _mainNavigation = navigation;
            _mainNavigation.Navigated += MainNavigated;
         }
      }
      OperationStartupMetrics.Mark("main-module-ready");

      // 模块加载完成后再发起区域导航，Prism 会在此时按需创建目标 View。
      // 这比启动时 RegisterViewWithRegion 更适合当前菜单式界面，因为未访问的页面不会被提前创建。
      manager.RequestNavigate(RegionConstant.MainRegion, menu.ViewName, result =>
      {
         if (result.Result != true && _navigationTarget == menu.ViewName) _navigationTarget = null;
      });
   }

   private void MainNavigated(object? sender, RegionNavigationEventArgs e)
   {
      var target = e.Uri.OriginalString.Split('?')[0];
      var menu = MenuInfos?.FirstOrDefault(item => item.ViewName == target);
      if (menu is null) return;
      _navigationTarget = target;
      CurrentMenu = menu;
   }
}
