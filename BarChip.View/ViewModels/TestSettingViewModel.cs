using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using BarChip.Language;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using AutoMapper;
using Prism.Mvvm;
using Prism.Regions;
using BarChip.View.Constant;
using BarChip.View.Interfaces;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;
using HandyControl.Tools.Extension;

namespace BarChip.View.ViewModels;

public partial class TestSettingViewModel(
   IRegionManager manager, IMapper mapper,
   OnDemandModuleLoader moduleLoader,
   AppContext context) : BindableBase
{

   //public ObservableCollection<ConditionPageItem> ConditionItems { get; } = [
   //  new() {Title = LangService.Instance.GetValue("TsvMenuTest"),NavigateView = nameof(TestConditionView)},
   //  new() {Title =  LangService.Instance.GetValue("TsvMenuMetering"),NavigateView = nameof(MeteringConditionView)},
   //  new() {Title = LangService.Instance.GetValue("TsvMenuEa"),NavigateView = nameof(EaConditionView)},
   //  new() {Title = LangService.Instance.GetValue("TsvMenuSpectral"),NavigateView = nameof(SpectralConditionView)},
   //  new() {Title = LangService.Instance.GetValue("TsvMenuTemperature"),NavigateView = nameof(TemperatureView)},
   //  new() {Title = LangService.Instance.GetValue("TsvMenuQualification"),NavigateView = nameof(QualificationView) },
   //  new() {Title = LangService.Instance.GetValue("TsvMenuClassification"),NavigateView = nameof(ClassificationView)},
   //  new() {Title = LangService.Instance.GetValue("TsvMenuCurvilinear"),NavigateView = nameof(CurvilinearView)},
   //  new() {Title = LangService.Instance.GetValue("TsvMenuOther")}
   //];


   public ObservableCollection<StationInfo>? StationInfos { get; } = [];


   /// <summary>
   /// 添加工位配置
   /// </summary>
   [RelayCommand]
   private async Task AddStationAsync()
   {
      var info = await Dialog.Show<StationInfoView>(token: "HomePage").Initialize<StationInfoViewModel>(s => { })
         .GetResultAsync<StationInfoBase?>();
      if (null == info)
         return;
      var station = mapper.Map<StationInfo>(info);
      StationInfos?.Add(station);
   }

   /// <summary>
   /// 编辑工位信息
   /// </summary>
   /// <param name="station"></param>
   [RelayCommand]
   protected async Task ModifyStationAsync(StationInfo? station)
   {
      if (null == station || null == StationInfos)
         return;
      var info = await Dialog.Show<StationInfoView>(token: "HomePage")
         .Initialize<StationInfoViewModel>(s => s.Result = mapper.Map<StationInfoBase>(station))
         .GetResultAsync<StationInfoBase?>();
      if (null != info)
         station = mapper.Map(info, station);
   }

   /// <summary>
   /// 删除工位
   /// </summary>
   /// <param name="station"></param>
   [RelayCommand]
   protected void DeleteStation(StationInfo? station)
   {
      if (null == station)
         return;
      Growl.Ask(new GrowlInfo
      {
         Message = $"确认删除 [{station.Description}]?",
         CancelStr = "否",
         ConfirmStr = "是",
         Token = "HomePage",
         ActionBeforeClose = s =>
         {
            if (s)
               StationInfos?.Remove(station);
            return true;
         }
      });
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

   [RelayCommand]
   private void NavigateConditionRegion(string viewName)
   {
     
      if (string.IsNullOrEmpty(viewName))
         return;

      // 条件页的导航注册被放在 ConditionNavigationModule 中。
      // 只有用户进入参数设置并实际需要某个条件页时，才加载这个模块并注册这些 View。
      // 这样不会在应用启动、登录完成、或停留在其它主页面时初始化参数条件页相关导航。
      moduleLoader.Load(PrismModuleNames.ConditionNavigationModule);

      // 模块加载后再导航到具体条件页；Prism 会按目标 NavigateView 创建对应 UserControl。
      // 后续如果条件页面非常重，可以继续结合 IRegionMemberLifetime / KeepAlive 控制视图缓存策略。
      manager.RequestNavigate(RegionConstant.ConditionRegion, viewName, result =>
      {
         var activeView = manager.Regions[RegionConstant.ConditionRegion].ActiveViews.OfType<UserControl>().FirstOrDefault();
        // ConditionBase = activeView?.DataContext as ConditionBaseViewModel;
      });
   }
}
