using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using BarChip.Language;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Prism.Mvvm;
using Prism.Regions;
using BarChip.View.Constant;
using BarChip.View.Interfaces;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class TestSettingViewModel(
   IRegionManager manager,
   OnDemandModuleLoader moduleLoader,
   AppContext context) : BindableBase
{
   private ConditionPageItem? _currentItem;

   public ObservableCollection<ConditionPageItem> ConditionItems { get; } = [
     new() {Title = LangService.Instance.GetValue("TsvMenuTest"),NavigateView = nameof(TestConditionView)},
     new() {Title =  LangService.Instance.GetValue("TsvMenuMetering"),NavigateView = nameof(MeteringConditionView)},
     new() {Title = LangService.Instance.GetValue("TsvMenuEa"),NavigateView = nameof(EaConditionView)},
     new() {Title = LangService.Instance.GetValue("TsvMenuSpectral"),NavigateView = nameof(SpectralConditionView)},
     new() {Title = LangService.Instance.GetValue("TsvMenuTemperature"),NavigateView = nameof(TemperatureView)},
     new() {Title = LangService.Instance.GetValue("TsvMenuQualification"),NavigateView = nameof(QualificationView) },
     new() {Title = LangService.Instance.GetValue("TsvMenuClassification"),NavigateView = nameof(ClassificationView)},
     new() {Title = LangService.Instance.GetValue("TsvMenuCurvilinear"),NavigateView = nameof(CurvilinearView)},
     new() {Title = LangService.Instance.GetValue("TsvMenuOther")}
   ];

   /// <summary>
   /// 当前选中页签
   /// </summary>
   public ConditionPageItem? CurrentItem
   {
      get => _currentItem;
      set => SetProperty(ref _currentItem, value);
   }

   /// <summary>
   /// 当前显示条件viewModel
   /// </summary>
   public ConditionBaseViewModel? ConditionBase
   {
      get;
      set => SetProperty(ref field, value);
   }

   [RelayCommand]
   private void Loaded()
   {
      CurrentItem = ConditionItems.FirstOrDefault();
      if (CurrentItem is not null)
         // 默认条件页也通过统一导航入口打开。
         // 避免 Loaded 中直接 RequestNavigate，导致后续忘记先加载 ConditionNavigationModule。
         NavigateConditionRegion(CurrentItem);
   }

   [RelayCommand]
   private void PageChanged(ConditionPageItem item)
   {
      NavigateConditionRegion(item);
   }

   /// <summary>
   /// 数据保存
   /// </summary>
   [RelayCommand]
   private void SaveData()
   {
      Growl.Ask(new GrowlInfo
      {
         Message = LangService.Instance.GetValue("TsvSaveTip"),
         ConfirmStr = LangService.Instance.GetValue("TsvSure"),
         CancelStr = LangService.Instance.GetValue("TsvCancel"),
         Token = "TestSetting",
         ActionBeforeClose =
             s =>
             {
                Application.Current.Dispatcher.BeginInvoke(async () =>
                {
                   //获取所有活跃视图，也就是已点击加载的视图，因为各个条件视图是导航加载的没法不想原始的TabControl在一个视图中，导航加载的好处就是单个视图元素不会过多
                   var views = manager.Regions[RegionConstant.ConditionRegion].ActiveViews;
                   if (views != null && views.Any())
                      foreach (var view in views)
                      {
                         //遍历所有激活视图，并且是UserControl，且DataContext实现了接口IDataSave的模型才会执行保存
                         if (view is UserControl { DataContext: IDataSave save })
                            await save.SaveAsync();
                      }

                   await context.SaveAsync();
                });
               return true;
            }
      });
   }

   private void NavigateConditionRegion(ConditionPageItem item)
   {
      CurrentItem = item;
      if (string.IsNullOrEmpty(item.NavigateView))
         return;

      // 条件页的导航注册被放在 ConditionNavigationModule 中。
      // 只有用户进入参数设置并实际需要某个条件页时，才加载这个模块并注册这些 View。
      // 这样不会在应用启动、登录完成、或停留在其它主页面时初始化参数条件页相关导航。
      moduleLoader.Load(PrismModuleNames.ConditionNavigationModule);

      // 模块加载后再导航到具体条件页；Prism 会按目标 NavigateView 创建对应 UserControl。
      // 后续如果条件页面非常重，可以继续结合 IRegionMemberLifetime / KeepAlive 控制视图缓存策略。
      manager.RequestNavigate(RegionConstant.ConditionRegion, item.NavigateView, result =>
      {
         var activeView = manager.Regions[RegionConstant.ConditionRegion].ActiveViews.OfType<UserControl>().FirstOrDefault();
         ConditionBase = activeView?.DataContext as ConditionBaseViewModel;
      });
   }
}
