using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using BarChip.View.Constant;
using BarChip.View.Profiles;
using BarChip.View.Views;

namespace BarChip.View.ViewModels;

/// <summary>
/// 系统配置
/// </summary>
public partial class SystemSettingViewModel(OnDemandModuleLoader moduleLoader,IRegionManager manager) : BindableBase
{

   [RelayCommand]
   private void Loaded()
   {
      var activeView = manager.Regions[RegionConstant.SystemSetting].ActiveViews.FirstOrDefault();
      if(null == activeView)
         NavigateSystemRegion(nameof(HardwareView));
   }

   [RelayCommand]
   private void NavigateSystemRegion(string viewName)
   {
      if(string.IsNullOrEmpty(viewName))
         return;
      moduleLoader.Load(PrismModuleNames.SystemNavigationModule);

      manager.RequestNavigate(RegionConstant.SystemSetting,viewName, _ =>
      {

      });
   }
}
