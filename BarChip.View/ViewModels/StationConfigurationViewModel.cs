using BarChip.View.Services.Devices;
using BarChip.View.Services.Stations;
using AutoMapper;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Profiles;
using BarChip.View.Store;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>工位导航容器；增删改、设备校验及保存共用现有工作区。</summary>
public partial class StationConfigurationViewModel : BarChip.Share.Localization.LocalizedBindableBase, INavigationAware, IConditionDraft, IModelDraftCheckpoint
{
   private readonly IRegionManager _manager;
   private readonly OnDemandModuleLoader _modules;
   private readonly StationSelectionStore _selection;
   private readonly IMapper _mapper;
   private IRegion? _flowRegion;
   private bool _active;
   private string _tab = "Basic";

   public StationConfigurationViewModel(TestSettingViewModel workspace, IRegionManager manager,
      OnDemandModuleLoader modules, StationSelectionStore selection, AppContext context, HardwareService hardware, IMapper mapper)
   {
      Workspace = workspace; _manager = manager; _modules = modules; _selection = selection;
      _context = context; _hardware = hardware;
      _mapper = mapper;
      context.RegisterModelDraft(this);
      PropertyChangedEventManager.AddHandler(workspace, WorkspaceChanged, "");
      WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
      WeakEventManager<AppContext, StationRemovedEventArgs>.AddHandler(context, nameof(context.StationRemoved), (_, _) => ClearHistory());
      WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(context, nameof(context.ActiveModelChanged), (_, _) => ClearHistory());
      WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context, nameof(context.StationConfigurationChanged), StationChanged);
   }

   public TestSettingViewModel Workspace { get; }
   public ObservableCollection<StationCondition>? Stations => Workspace.Stations;
   public StationCondition? CurrentStation { get => Workspace.CurrentStation; set => Workspace.CurrentStation = value; }
   public bool HasStation => CurrentStation is not null;
   public bool ShowStationActions => false;
   public bool ShowStationDelete => true;
   [Language.LocalizedProperty] public string StationName => CurrentStation?.Info?.Description ?? Language.LangService.Instance.GetValue("UiNoStationSelected");
   public IAsyncRelayCommand<StationCondition?> ModifyStationCommand => Workspace.ModifyStationCommand;
   public IRelayCommand<StationCondition?> DeleteStationCommand => Workspace.DeleteStationCommand;
   public IRelayCommand SaveDataCommand => Workspace.SaveDataCommand;
   public string? NavigationError { get; private set => SetProperty(ref field, value); }

   public string CurrentTab
   {
      get => _tab;
      set
      {
         if (value is not ("Basic" or "Flow")) return;
         if (value == "Flow" && (!PermissionSession.Current.CanNavigate(nameof(FlowConfigurationView)) || !ApplyCurrentDraft()))
         { RaisePropertyChanged(nameof(CurrentTab)); return; }
         if (SetProperty(ref _tab, value))
         {
            Editor?.CancelColorCommand.Execute(null);
            Editor?.DismissDevicePicker();
            NavigateTab();
         }
      }
   }

   [RelayCommand]
   private async Task LoadedAsync()
   {
      _active = true;
      await Workspace.InitializeWorkspaceAsync();
      if (!_active) return;
      RestoreSelection();
      SelectEditor();
      AddStationCommand.NotifyCanExecuteChanged();
      RegionManager.UpdateRegions();
      NavigateTab();
      await Workspace.InitializeHardwareAsync();
   }

   [RelayCommand]
   private void Unloaded()
   {
      Editor?.CancelColorCommand.Execute(null);
      Editor?.DismissDevicePicker();
      _active = false;
      DeactivateFlow();
   }

   [RelayCommand]
   private void SelectTab(string? tab)
   {
      if (tab is not ("Basic" or "Flow")) return;
      if (tab == "Flow" && !PermissionSession.Current.CanNavigate(nameof(FlowConfigurationView))) return;
      CurrentTab = tab;
   }

   [RelayCommand]
   private void OpenTestParameters()
   {
      if (CurrentStation is not { } station || !PermissionSession.Current.CanNavigate(nameof(TestSettingView))) return;
      if (!ApplyCurrentDraft()) { CurrentTab = "Basic"; return; }
      _manager.RequestNavigate(RegionConstant.MainRegion, nameof(TestSettingView), StationNavigation.For(station.Id, fromConfiguration: true));
   }

   [RelayCommand]
   private void OpenHardware()
   {
      if (!PermissionSession.Current.CanNavigate(nameof(HardwareView))) return;
      var parameters = CurrentStation is { } station ? StationNavigation.For(station.Id) : new NavigationParameters();
      parameters.Add("SettingsPage", nameof(HardwareView));
      parameters.Add("ReturnToStation", true);
      _manager.RequestNavigate(RegionConstant.MainRegion, nameof(SystemSettingView), parameters);
   }

   private void RestoreSelection()
   {
      CurrentStation = Stations?.FirstOrDefault(s => s.Id == _selection.StationId) ?? Stations?.FirstOrDefault();
      if (CurrentStation is null) _selection.StationId = null;
   }

   private void WorkspaceChanged(object? sender, PropertyChangedEventArgs args)
   {
      if (args.PropertyName == nameof(Workspace.Stations)) RaisePropertyChanged(nameof(Stations));
      if (args.PropertyName == nameof(Workspace.CurrentStation))
      {
         RaisePropertyChanged(nameof(CurrentStation)); RaisePropertyChanged(nameof(HasStation));
         SelectEditor();
         if (CurrentTab == "Flow" && !ApplyCurrentDraft()) CurrentTab = "Basic";
         NavigateTab();
      }
      if (args.PropertyName is nameof(Workspace.CurrentStation) or nameof(Workspace.HasStationChanges))
         RaisePropertyChanged(nameof(StationName));
      if (args.PropertyName is nameof(Workspace.HasStationChanges) or nameof(Workspace.IsSaving)) NotifyDraftState();
   }

   private void NavigateTab()
   {
      if (!_active) return;
      if (_manager.Regions.ContainsRegionWithName(RegionConstant.StationConfigurationRegion))
         _flowRegion = _manager.Regions[RegionConstant.StationConfigurationRegion];
      if (_flowRegion is null) return;
      NavigationError = null;
      if (CurrentTab != "Flow" || CurrentStation is null || !PermissionSession.Current.CanNavigate(nameof(FlowConfigurationView)))
      { DeactivateFlow(); return; }
      _modules.Load(PrismModuleNames.ConditionNavigationModule);
      _modules.Load(PrismModuleNames.FlowRuntimeModule);
      _flowRegion.RequestNavigate(nameof(FlowConfigurationView), result =>
      {
         if (result.Result == true) return;
         NavigationError = Language.LangService.Instance.Format("UiFailedToLoadFlowConfiguration0", result.Error?.Message);
         DeactivateFlow();
      }, StationNavigation.For(CurrentStation.Id, fromConfiguration: true));
   }

   private void DeactivateFlow()
   {
      if (_flowRegion is null) return;
      foreach (var view in _flowRegion.ActiveViews.ToArray())
      {
         if (view is FrameworkElement { DataContext: FlowConfigurationViewModel flow }) flow.StopRun();
         _flowRegion.Deactivate(view);
      }
   }

   private void ClearHistory() => _flowRegion?.NavigationService.Journal.Clear();
   private void AccessChanged(object? sender, EventArgs args)
   {
      Editor?.CancelColorCommand.Execute(null);
      AddStationCommand.NotifyCanExecuteChanged();
      RaisePropertyChanged(nameof(CanEdit));
      if (CurrentTab == "Flow" && !PermissionSession.Current.CanNavigate(nameof(FlowConfigurationView))) CurrentTab = "Basic";
      if (!PermissionSession.Current.CanNavigate(nameof(StationConfigurationView))) DeactivateFlow();
   }
   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      if (navigationContext.Parameters.TryGetValue<Guid>("StationId", out var id)) _selection.StationId = id;
   }
   public void OnNavigatedFrom(NavigationContext navigationContext)
   {
      ApplyCurrentDraft();
      Unloaded();
   }
}
