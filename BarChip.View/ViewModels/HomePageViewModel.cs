using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using BarChip.Language;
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
using BarChip.View.Services;
using BarChip.View.Utils;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;
using Dialog = HandyControl.Controls.Dialog;

namespace BarChip.View.ViewModels;

public partial class HomePageViewModel(
    IRegionManager manager,
    OnDemandModuleLoader moduleLoader,
    AppContext context,
    ThemeService themeService) : BindableBase
{
   private Task? _initialization;
   private string? _navigationTarget;
   public ThemeService Theme { get; } = themeService;
   public Conditions.OperationCondition? Operation => context.Condition?.OperationCondition;
   public IReadOnlyList<OperationModeItem> OperationModes => Enums.OperationModes.All;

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

   [RelayCommand]
   private void CloseHeaderMenus()
   {
      ThemeOpen = false;
      LanguageOpen = false;
      PopupOpen = false;
   }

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

   public ObservableCollection<MenuInfo>? MenuInfos { get; } = [];

   /// <summary>
   /// 用户按钮点击弹出菜单操作
   /// </summary>
   /// <param name="operation">菜单操作类型 详情查看枚举UserOperation</param>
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
         await Dialog.Show(new AccountDialogView { DataContext = model }, "HomePage").GetResultAsync<bool>();
      }
      catch
      {
         HandyControl.Controls.Growl.Warning(new HandyControl.Data.GrowlInfo
         { Message = "无法打开账号操作，请稍后重试。", Token = "HomePage" });
      }
      finally { model?.ClearSensitiveData(); }
   }

   [RelayCommand]
   private void LanguageSwitch(LanguageInfo? language)
   {
      if (null == language)
         return;
      LanguageOpen = false;
      context.Language = language;
      LangService.Instance.SwitchLang(language.Code);
      // Growl.Success(new GrowlInfo
      // {
      //     Message = LangService.Instance.GetValue("LanguageSwitchTip"), ShowCloseButton = false, ShowDateTime = true,
      //     WaitTime = 3, Token = "HomePage"
      // });
      // await context.SaveLanguageAsync();
   }

   [RelayCommand]
   private void Minimize()
   {
      Application.Current.MainWindow?.WindowState = WindowState.Minimized;
   }

   [RelayCommand]
   private void StateChanged()
   {
      var window = Application.Current.MainWindow;
      window?.WindowState = window.WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
   }

   [RelayCommand]
   private void Close()
   {
      Application.Current.Shutdown();
   }


   [RelayCommand]
   private Task LoadedAsync() => _initialization ??= InitializeAsync();

   private async Task InitializeAsync()
   {
      WeakEventManager<AppContext, EventArgs>.AddHandler(context, nameof(context.ParametersInitialized), OnParametersInitialized);
      WeakEventManager<AppContext, BarChip.View.Store.ActiveModelChangedEventArgs>.AddHandler(context,
         nameof(context.ActiveModelChanged), (_, _) => Application.Current.Dispatcher.BeginInvoke(
            new Action(() => RaisePropertyChanged(nameof(Operation)))));
      // 菜单不依赖生产配置；先导航首页，让骨架有机会绘制。
      var menus = await ResourceLoader.LoadJsonFromResourceAsync<List<MenuInfo>>("BarChip.View.Settings.menus.json");
      if (menus?.Any() == true)
      {
         MenuInfos?.Clear();
         menus.ForEach(p => p.Title = LangService.Instance.GetValue(p.Title!));
         MenuInfos.AddRange(menus);
         CurrentMenu = MenuInfos?.FirstOrDefault();
      }
      try { await context.InitParam; RaisePropertyChanged(nameof(Operation)); }
      catch { /* 首页负责显示配置错误与重试入口。 */ }
   }

   private void OnParametersInitialized(object? sender, EventArgs e)
      => Application.Current.Dispatcher.BeginInvoke(new Action(() => RaisePropertyChanged(nameof(Operation))));

   [RelayCommand]
   private void MenuChanged(SelectionChangedEventArgs? args)
   {
      // 事件发生时 CommandParameter 的绑定可能尚未更新，直接使用本次新增的选中项。
      var menu = args?.AddedItems.OfType<MenuInfo>().FirstOrDefault();
      if (menu is not null) CurrentMenu = menu;
   }

   [RelayCommand]
   private async Task ShowAboutUsAsync()
   {
      _ = await Dialog.Show<AboutUsView>(token: "HomePage").Initialize<AboutUsViewModel>(s => { })
          .GetResultAsync<bool>();
   }

   [RelayCommand]
   private async Task ShowPolicyAsync()
   {
      _ = await Dialog.Show<PermissionManagementView>(token: "HomePage")
          .Initialize<PermissionManagementViewModel>(_ => { }).GetResultAsync<bool>();
   }

   private void NavigateMainRegion(MenuInfo? menu)
   {
      // 初始化绑定或清空选择时，不使用空菜单覆盖当前选择。
      if (menu is null)
         return;

      if (string.IsNullOrEmpty(menu.ViewName))
         return;

      if (_navigationTarget == menu.ViewName) return;
      _navigationTarget = menu.ViewName;

      // 菜单配置中的 ViewName 只是 Prism 导航名，例如 OperationView。
      // 这些导航名是在 MainNavigationModule.RegisterTypes 里注册的；
      // 因此导航前先加载 MainNavigationModule，保证 RequestNavigate 能解析到对应 View。
      // OnDemandModuleLoader 会自动去重，多次菜单切换不会重复初始化模块。
      moduleLoader.Load(PrismModuleNames.MainNavigationModule);
      OperationStartupMetrics.Mark("main-module-ready");

      // 模块加载完成后再发起区域导航，Prism 会在此时按需创建目标 View。
      // 这比启动时 RegisterViewWithRegion 更适合当前菜单式界面，因为未访问的页面不会被提前创建。
      manager.RequestNavigate(RegionConstant.MainRegion, menu.ViewName, result =>
      {
         if (result.Result != true && _navigationTarget == menu.ViewName) _navigationTarget = null;
      });
   }
}
