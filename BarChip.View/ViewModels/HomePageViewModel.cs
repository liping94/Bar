using BarChip.Share.Themes;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using BarChip.Language;
using BarChip.Language.Models;
using BarChip.PermissionControl.ViewModels;
using BarChip.PermissionControl.Views;
using Prism.Mvvm;
using Prism.Regions;
using System.Collections.ObjectModel;
using System.Windows;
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
    AppContext context) : BindableBase
{
    private MenuInfo? _currentMenu;
    private bool _popupOpen;

    public MenuInfo? CurrentMenu
    {
        get => _currentMenu;
        set => SetProperty(ref _currentMenu, value);
    }

    /// <summary>
    /// Popup是否展开
    /// </summary>
    public bool PopupOpen
    {
        get => _popupOpen;
        set => SetProperty(ref _popupOpen, value);
    }

    /// <summary>
    /// 语言选择展开
    /// </summary>
    public bool LanguageOpen
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool ThemeOpen
    {
        get;
        set => SetProperty(ref field, value);
    }

    private AppTheme _selectedTheme = AppThemeManager.CurrentTheme;

    public AppTheme SelectedTheme
    {
        get => _selectedTheme;
        private set => SetProperty(ref _selectedTheme, value);
    }

    public ObservableCollection<MenuInfo>? MenuInfos { get; } = [];
    public ObservableCollection<ThemeOption> ThemeOptions { get; } =
    [
        new ThemeOption(AppTheme.Light, "浅色"),
        new ThemeOption(AppTheme.Dark, "深色")
    ];

    /// <summary>
    /// 用户按钮点击弹出菜单操作
    /// </summary>
    /// <param name="operation">菜单操作类型 详情查看枚举UserOperation</param>
    [RelayCommand]
    private void PopupItemClick(UserOperation operation)
    {
        switch (operation)
        {
            case UserOperation.ChangeAccount:
                break;
            case UserOperation.ModifyPassword:
                break;
        }

        PopupOpen = false;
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
    private async Task ThemeSwitch(ThemeOption? theme)
    {
        if (theme is null)
            return;

        ThemeOpen = false;
        SelectedTheme = theme.Theme;
        await ThemeService.SaveAsync(theme.Theme);
    }

    [RelayCommand]
    private void Minimize()
    {
        Application.Current.MainWindow.WindowState = WindowState.Minimized;
    }

    [RelayCommand]
    private void StateChanged()
    {
        var window = Application.Current.MainWindow;
        window.WindowState = window.WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
    }

    [RelayCommand]
    private void Close()
    {
        Application.Current.Shutdown();
    }

    [RelayCommand]
    private async Task LoadedAsync()
    {
        //获取菜单配置
        var menus = await ResourceLoader.LoadJsonFromResourceAsync<List<MenuInfo>>("BarChip.View.Settings.menus.json");
        if (menus?.Any() == true)
        {
            MenuInfos?.Clear();
            menus.ForEach(p => p.Title = BarChip.Language.LangService.Instance.GetValue(p.Title!));
            MenuInfos.AddRange(menus);
            CurrentMenu = MenuInfos?.FirstOrDefault();
            if (CurrentMenu is not null)
                // 首页首次加载时也走同一个导航入口。
                // 这样默认页面和用户手动切换菜单的行为一致，都会先确保主导航模块已加载。
                NavigateMainRegion(CurrentMenu);
        }

        await context.InitParam;
    }

    [RelayCommand]
    private void MenuChanged(MenuInfo menu)
    {
        NavigateMainRegion(menu);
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
            .Initialize<PermissionManagementViewModel>(s => { }).GetResultAsync<bool>();
    }

    private void NavigateMainRegion(MenuInfo menu)
    {
        CurrentMenu = menu;
        if (string.IsNullOrEmpty(menu.ViewName))
            return;

        // 菜单配置中的 ViewName 只是 Prism 导航名，例如 OperationView。
        // 这些导航名是在 MainNavigationModule.RegisterTypes 里注册的；
        // 因此导航前先加载 MainNavigationModule，保证 RequestNavigate 能解析到对应 View。
        // OnDemandModuleLoader 会自动去重，多次菜单切换不会重复初始化模块。
        moduleLoader.Load(PrismModuleNames.MainNavigationModule);

        // 模块加载完成后再发起区域导航，Prism 会在此时按需创建目标 View。
        // 这比启动时 RegisterViewWithRegion 更适合当前菜单式界面，因为未访问的页面不会被提前创建。
        manager.RequestNavigate(RegionConstant.MainRegion, menu.ViewName);
    }
}
