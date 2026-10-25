using System.Windows;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Store;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>按页面类型复用；工位配置始终由 AppContext 持有。</summary>
public abstract class StationPageViewModel : BindableBase, INavigationAware
{
   private readonly AppContext _context;
   private StationCondition? _station;

   public StationCondition? Station
   {
      get => _station;
      private set => SetProperty(ref _station, value);
   }

   protected StationPageViewModel(AppContext context)
   {
      _context = context;
      // 包含已导航离开的页面；弱事件不会让配置根对象长期持有页面。
      WeakEventManager<AppContext, StationRemovedEventArgs>.AddHandler(
         context, nameof(context.StationRemoved), OnStationRemoved);
      WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(
         context, nameof(context.ActiveModelChanged), (_, _) =>
         {
            if (Station is { } station && context.Condition?.StationConditions.Contains(station) != true)
               ClearStation(station.Id);
         });
   }

   private void OnStationRemoved(object? sender, StationRemovedEventArgs args) => ClearStation(args.StationId);

   public void ClearStation(Guid stationId)
   {
      if (Station?.Id != stationId)
         return;
      Station = null;
      OnStationChanged(null);
   }

   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      try
      {
         var station = StationNavigation.Resolve(_context, navigationContext.Parameters);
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

   protected virtual void OnStationChanged(StationCondition? station) { }
   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   public void OnNavigatedFrom(NavigationContext navigationContext) { }
}
