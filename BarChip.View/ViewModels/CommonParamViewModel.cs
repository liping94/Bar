using Prism.Mvvm;
using Prism.Regions;
using BarChip.View.Models;
using BarChip.View.Constant;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class CommonParamViewModel(IRegionManager manager) : BindableBase, INavigationAware
{
    private bool _active;
    public IReadOnlyList<ConditionPageItem> Items { get; } = new[]
    {
        new ConditionPageItem { Title = "曲线坐标", NavigateView = nameof(Views.CurvilinearView) },
        new ConditionPageItem { Title = "CSV 导出", NavigateView = nameof(Views.CsvDesignerView) }
    };
    public ConditionPageItem? CurrentPage { get; set { if (SetProperty(ref field, value)) Navigate(); } }
    public string? NavigationError { get; private set => SetProperty(ref field, value); }
    [RelayCommand] private void Loaded() { RegionManager.UpdateRegions(); Navigate(); }
    private void Navigate()
    {
        if (!_active || CurrentPage?.NavigateView is null || !manager.Regions.ContainsRegionWithName(RegionConstant.CommonParameterRegion)) return;
        manager.RequestNavigate(RegionConstant.CommonParameterRegion, CurrentPage.NavigateView, r => NavigationError = r.Result == true ? null : $"导航失败：{r.Error?.Message}");
    }
    public void OnNavigatedTo(NavigationContext context) { _active = true; if (CurrentPage is null) CurrentPage = Items[0]; else Navigate(); }
    public bool IsNavigationTarget(NavigationContext context) => true;
    public void OnNavigatedFrom(NavigationContext context) => _active = false;
}
