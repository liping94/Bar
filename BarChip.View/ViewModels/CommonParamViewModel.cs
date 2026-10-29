using Prism.Mvvm;
using Prism.Regions;
using BarChip.View.Models;
using BarChip.View.Constant;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Windows;
using BarChip.PermissionControl;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 CommonParamViewModel 实例。
/// </summary>
/// <param name="manager">Prism 区域管理器。</param>
public partial class CommonParamViewModel(IRegionManager manager) : BindableBase, INavigationAware
{
    private bool _active;
    private bool _subscribed;
    /// <summary>
    /// 条目集合。
    /// </summary>
    public ObservableCollection<ConditionPageItem> Items { get; } = new();
    /// <summary>
    /// 当前页面。
    /// </summary>
    public ConditionPageItem? CurrentPage { get; set { if (SetProperty(ref field, value)) Navigate(); } }
    /// <summary>
    /// 导航目标错误信息。
    /// </summary>
    public string? NavigationError { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 在页面加载后初始化内容和导航。
    /// </summary>
    [RelayCommand] private void Loaded() { RegionManager.UpdateRegions(); Navigate(); }
    /// <summary>
    /// 导航到当前选中的页面。
    /// </summary>
    private void Navigate()
    {
        if (!_active || CurrentPage?.NavigateView is null || !manager.Regions.ContainsRegionWithName(RegionConstant.CommonParameterRegion)) return;
        if (!PermissionSession.Current.CanNavigate(CurrentPage.NavigateView)) return;
        manager.RequestNavigate(RegionConstant.CommonParameterRegion, CurrentPage.NavigateView, r => NavigationError = r.Result == true ? null : BarChip.Language.LangService.Instance.Format("UiNavigationFailed0", r.Error?.Message));
    }
    /// <summary>
    /// 接收导航参数并刷新当前页面的数据。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    public void OnNavigatedTo(NavigationContext context)
    {
        _active = true;
        if (!_subscribed) { WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged); _subscribed = true; }
        RefreshPages();
    }
    /// <summary>
    /// 在权限变化后刷新可见内容和命令状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void AccessChanged(object? sender, EventArgs e) { if (_active) RefreshPages(); }
    /// <summary>
    /// 刷新可导航页面集合。
    /// </summary>
    private void RefreshPages()
    {
        var previous = CurrentPage?.NavigateView;
        Items.Clear();
        foreach (var page in ApplicationPermissions.Leaves(ApplicationPermissions.CommonParameters).Where(p => PermissionSession.Current.CanAccess(p.Code)))
            Items.Add(new ConditionPageItem { Title = page.Name, NavigateView = page.View });
        if (manager.Regions.ContainsRegionWithName(RegionConstant.CommonParameterRegion))
        {
            var region = manager.Regions[RegionConstant.CommonParameterRegion];
            foreach (var view in region.ActiveViews.ToArray()) region.Deactivate(view);
            region.NavigationService.Journal.Clear();
        }
        CurrentPage = Items.FirstOrDefault(p => p.NavigateView == previous) ?? Items.FirstOrDefault();
        Navigate();
    }
    /// <summary>
    /// 判断当前页面实例能否复用于本次导航。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <returns>当前页面实例能否复用于本次导航的判断结果。</returns>
    public bool IsNavigationTarget(NavigationContext context) => true;
    /// <summary>
    /// 处理离开页面时的状态保存和清理。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    public void OnNavigatedFrom(NavigationContext context) => _active = false;
}
