using BarChip.View.Conditions;
using BarChip.View.Interfaces;
using BarChip.View.Models;
using BarChip.View.Uc.UcMetering.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using BarChip.View.Views;
using HandyControl.Controls;
using HandyControl.Tools.Extension;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 条件基类
/// </summary>
public abstract partial class ConditionBaseViewModel : BindableBase, IDataSave
{
   protected readonly AppContext Context;



   /// <summary>
   /// 视图中的控件集合模型
   /// </summary>
   public ObservableCollection<CalcBaseViewModel>? UcItems
   {
      get;
      set => SetProperty(ref field, value);
   } = [];




   /// <summary>
   /// Popup展示状态
   /// </summary>
   public bool PopupExpanded
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 保存操作
   /// </summary>
   /// <returns></returns>
   public abstract Task<bool> SaveAsync();

   /// <summary>
   /// 初始化参数
   /// </summary>
   /// <returns></returns>
   public abstract Task<bool> InitParametersAsync();


   /// <summary>
   /// 左台或者右台参数信息
   /// </summary>
   public StationCondition? StationCondition { get; set; }


   protected ConditionBaseViewModel(AppContext context)
   {
      Context = context;
   }

   /// <summary>
   /// 工位切换变更
   /// </summary>
   /// <param name="stationInfo"></param>
   [RelayCommand]
   private async Task StationChangedAsync(StationInfo? stationInfo)
   {
      if (null == stationInfo)
         return;
      //切换时强制保存一次当前缓存信息到公共参数 避免参数切换未保存再切回失效
      await SaveAsync();
  
      await InitParametersAsync();
   }
 
}