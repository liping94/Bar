using System.Collections.ObjectModel;
using System.Windows;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>工位子页的导航容器，切换工位时保留当前页签。</summary>
public partial class ConditionBaseViewModel : BindableBase, INavigationAware
{
   private readonly AppContext _context;
   private readonly IRegionManager _manager;
   private readonly OnDemandModuleLoader _modules;
   private IRegion? _childRegion;
   private Guid? _stationId;
   private bool _active;
   private bool _pendingNavigation;
   private ConditionPageItem? _currentPage;
   private string? _navigationError;

   public ConditionBaseViewModel(AppContext context, IRegionManager manager, OnDemandModuleLoader modules)
   {
      _context = context;
      _manager = manager;
      _modules = modules;
      WeakEventManager<AppContext, StationRemovedEventArgs>.AddHandler(
         context, nameof(context.StationRemoved), OnStationRemoved);
      WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(
         context, nameof(context.ActiveModelChanged), (_, _) =>
         {
            if (_stationId is { } id && context.Condition?.StationConditions.All(s => s.Id != id) == true)
            {
               _stationId = null;
               _pendingNavigation = false;
               _childRegion?.NavigationService.Journal.Clear();
               ClearVisiblePage();
            }
         });
   }

   public ObservableCollection<ConditionPageItem> Items { get; } = [
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuTest"), NavigateView = "TestConditionView" },
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuMetering"), NavigateView = "MeteringConditionView" },
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuSpectral"), NavigateView = "SpectralConditionView" },
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuEa"), NavigateView = "EaConditionView" },
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuTemperature"), NavigateView = "TemperatureView" },
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuQualification"), NavigateView = "QualificationView" },
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuClassification"), NavigateView = "ClassificationView" },
      new() { Title = Language.LangService.Instance.GetValue("TsvMenuFlow"), NavigateView = "FlowConfigurationView" }
   ];

   public ConditionPageItem? CurrentPage
   {
      get => _currentPage;
      set
      {
         if (SetProperty(ref _currentPage, value))
         {
            _pendingNavigation = true;
            NavigateCurrentPage();
         }
      }
   }

   public string? NavigationError
   {
      get => _navigationError;
      private set => SetProperty(ref _navigationError, value);
   }

   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      try
      {
         _stationId = StationNavigation.Resolve(_context, navigationContext.Parameters).Id;
         _active = true;
         NavigationError = null;
         if (_currentPage is null)
         {
            _currentPage = Items.FirstOrDefault();
            RaisePropertyChanged(nameof(CurrentPage));
         }
         _pendingNavigation = true;
         NavigateCurrentPage();
      }
      catch (Exception ex)
      {
         _stationId = null;
         _pendingNavigation = false;
         ClearVisiblePage();
         NavigationError = $"导航失败：{ex.Message}";
         throw;
      }
   }

   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   public void OnNavigatedFrom(NavigationContext navigationContext) => _active = false;

   [RelayCommand]
   private void Loaded()
   {
      // 首次 OnNavigatedTo 可能早于嵌套区域注册；Loaded 补做这一次导航。
      RegionManager.UpdateRegions();
      NavigateCurrentPage();
   }

   private void NavigateCurrentPage()
   {
      if (!_active || !_pendingNavigation)
         return;
      if (!_manager.Regions.ContainsRegionWithName(RegionConstant.ConditionRegion))
         return;
      _childRegion = _manager.Regions[RegionConstant.ConditionRegion];
      if (_stationId is not Guid id || string.IsNullOrEmpty(CurrentPage?.NavigateView))
      {
         ClearVisiblePage();
         return;
      }

      _pendingNavigation = false;
      if (CurrentPage.NavigateView == nameof(Views.FlowConfigurationView)) _modules.Load(PrismModuleNames.FlowRuntimeModule);
      _manager.RequestNavigate(RegionConstant.ConditionRegion, CurrentPage.NavigateView, result =>
      {
         NavigationError = result.Result == true ? null : $"导航失败：{result.Error?.Message ?? "无法打开工位子页。"}";
         if (result.Result != true)
            ClearVisiblePage();
      }, StationNavigation.For(id));
   }

   private void ClearVisiblePage()
   {
      if (_childRegion is null)
         return;
      foreach (var view in _childRegion.ActiveViews.ToArray())
      {
         if (view is FrameworkElement { DataContext: StationPageViewModel page } && page.Station is { } station)
            page.ClearStation(station.Id);
         _childRegion.Deactivate(view);
      }
   }

   private void OnStationRemoved(object? sender, StationRemovedEventArgs args)
   {
      // 保存区域引用，容器暂时离开可视树时也能清理导航历史。
      _childRegion?.NavigationService.Journal.Clear();
      if (_stationId != args.StationId)
         return;
      _stationId = null;
      _pendingNavigation = false;
      ClearVisiblePage();
   }
}
