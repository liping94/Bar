using System.Windows;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Store;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 按页面类型复用；工位配置始终由 AppContext 持有。
/// </summary>
public abstract class StationPageViewModel : BarChip.Share.Localization.LocalizedBindableBase, INavigationAware
{
   protected AppContext Context { get; }
   private StationCondition? _station;
   private bool _configurationEntry;

   /// <summary>
   /// 工位。
   /// </summary>
   public StationCondition? Station
   {
      get => _station;
      private set => SetProperty(ref _station, value);
   }

   /// <summary>
   /// 初始化 StationPageViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   protected StationPageViewModel(AppContext context)
   {
      Context = context;
      // 包含已导航离开的页面；弱事件不会让配置根对象长期持有页面。
      WeakEventManager<AppContext, StationRemovedEventArgs>.AddHandler(
         context, nameof(context.StationRemoved), OnStationRemoved);
      WeakEventManager<AppContext, EventArgs>.AddHandler(context, nameof(context.StationParticipationChanged), (_, _) =>
      {
         if (!_configurationEntry && Station is { } station && !context.IsStationEnabled(station)) ClearStation(station.Id);
      });
      WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(
         context, nameof(context.ActiveModelChanged), (_, _) =>
         {
            if (Station is { } station && context.Condition?.StationConditions.Contains(station) != true)
               ClearStation(station.Id);
         });
   }

   /// <summary>
   /// 在工位删除后清理相关选择和页面状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnStationRemoved(object? sender, StationRemovedEventArgs args) => ClearStation(args.StationId);

   /// <summary>
   /// 清除当前工位引用及其页面数据。
   /// </summary>
   /// <param name="stationId">工位的稳定标识。</param>
   public void ClearStation(Guid stationId)
   {
      if (Station?.Id != stationId)
         return;
      Station = null;
      OnStationChanged(null);
   }

   /// <summary>
   /// 接收导航参数并刷新当前页面的数据。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   public virtual void OnNavigatedTo(NavigationContext navigationContext)
   {
      try
      {
         var station = StationNavigation.Resolve(Context, navigationContext.Parameters);
         _configurationEntry = StationNavigation.IsConfigurationEntry(navigationContext.Parameters);
         Station = station;
         OnStationChanged(station);
      }
      catch
      {
         Station = null;
         OnStationChanged(null);
         throw; // Prism 将异常传给导航完成回调，不能继续显示上一工位。
      }
   }

   /// <summary>
   /// 提供工位切换后的扩展入口，由具体参数页面加载配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected virtual void OnStationChanged(StationCondition? station) { }
   /// <summary>
   /// 判断当前页面实例能否复用于本次导航。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   /// <returns>当前页面实例能否复用于本次导航的判断结果。</returns>
   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   /// <summary>
   /// 提供页面离开时的扩展入口，基类不执行额外操作。
   /// </summary>
   /// <param name="navigationContext">导航上下文。</param>
   public virtual void OnNavigatedFrom(NavigationContext navigationContext) { }
}
