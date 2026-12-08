using System.Windows;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Share.Services;
using BarChip.View.Constant;
using BarChip.View.Profiles;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>根据当前权限导航到计划级编辑器，复用 Prism 缓存的页面和编辑草稿。</summary>
public sealed partial class PlanConfigurationViewModel : BindableBase
{
    private readonly AppContext _context;
    private readonly IRegionManager _manager;
    private readonly OnDemandModuleLoader _modules;
    private readonly INotificationService _notifications;
    private bool _loaded;

    public PlanConfigurationViewModel(AppContext context, IRegionManager manager, OnDemandModuleLoader modules,
        INotificationService notifications)
    {
        _context = context;
        _manager = manager;
        _modules = modules;
        _notifications = notifications;
        WeakEventManager<PermissionSession, EventArgs>.AddHandler(
            PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
    }

    public string? CurrentView { get; private set => SetProperty(ref field, value); }

    [RelayCommand]
    private async Task LoadedAsync()
    {
        _loaded = true;
        try
        {
            await _context.InitParam;
            if (!_loaded) return;
            RegionManager.UpdateRegions();
            RefreshNavigation();
        }
        catch (Exception ex)
        {
            if (_loaded) ShowError("UiInitializationFailed0", ex.Message);
        }
    }

    [RelayCommand]
    private void Unloaded() => _loaded = false;

    private void AccessChanged(object? sender, EventArgs e) => RefreshNavigation();

    private void RefreshNavigation()
    {
        if (!_loaded || !_context.ParametersLoaded || !_manager.Regions.ContainsRegionWithName(RegionConstant.PlanConfigurationRegion))
            return;
        var access = PermissionSession.Current;
        if (CurrentView is { } selected && access.CanNavigate(selected)) return;

        var region = _manager.Regions[RegionConstant.PlanConfigurationRegion];
        foreach (var view in region.ActiveViews.ToArray()) region.Deactivate(view);
        region.NavigationService.Journal.Clear();
        CurrentView = null;
        if (access.CanNavigate(nameof(ProductionPreflightView))) Navigate(nameof(ProductionPreflightView));
        else if (access.CanNavigate(nameof(CsvTemplateDesignerView))) Navigate(nameof(CsvTemplateDesignerView));
    }

    [RelayCommand]
    private void Navigate(string viewName)
    {
        if (viewName is not (nameof(ProductionPreflightView) or nameof(CsvTemplateDesignerView))
            || !_loaded || !_context.ParametersLoaded || !_manager.Regions.ContainsRegionWithName(RegionConstant.PlanConfigurationRegion)
            || viewName == CurrentView || !PermissionSession.Current.CanNavigate(viewName)) return;

        try
        {
            if (viewName == nameof(ProductionPreflightView)) _modules.Load(PrismModuleNames.FlowRuntimeModule);
            _manager.RequestNavigate(RegionConstant.PlanConfigurationRegion, viewName, result =>
            {
                if (result.Result == true) CurrentView = viewName;
                else
                {
                    RaisePropertyChanged(nameof(CurrentView));
                    ShowError("UiNavigationFailed0", result.Error?.Message ?? LangService.Instance.GetValue("UiCannotOpenSettings"));
                }
            });
        }
        catch (Exception ex)
        {
            RaisePropertyChanged(nameof(CurrentView));
            ShowError("UiNavigationFailed0", ex.Message);
        }
    }

    private void ShowError(string key, string detail)
    {
        var language = LangService.Instance;
        _notifications.Error(language.Format(key, language.TranslateMessage(detail)));
    }
}
