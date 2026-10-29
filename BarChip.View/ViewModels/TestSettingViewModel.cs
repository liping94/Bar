using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using BarChip.PermissionControl;
using AutoMapper;
using BarChip.Language;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using HandyControl.Tools.Extension;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 TestSettingViewModel 实例。
/// </summary>
/// <param name="manager">Prism 区域管理器。</param>
/// <param name="mapper">对象与文档的映射器。</param>
/// <param name="moduleLoader">按需模块加载器。</param>
/// <param name="context">应用型号与测试参数上下文。</param>
/// <param name="hardware">硬件访问服务。</param>
public partial class TestSettingViewModel(
   IRegionManager manager, IMapper mapper,
   OnDemandModuleLoader moduleLoader, AppContext context, HardwareService hardware,
   StationSelectionStore? selection = null) : BindableBase, INavigationAware
{
   private bool _initialized;
   private bool _viewLoaded;
   private bool _changingStations;
   private bool _savePromptOpen;
   private long _stationVersion;

   /// <summary>
   /// 设备信息摘要集合。
   /// </summary>
   public ObservableCollection<StationDeviceSummaryViewModel> DeviceSummaries { get; } = new();
   /// <summary>
   /// 工位配置是否存在修改。
   /// </summary>
   public bool HasStationChanges { get; private set => SetProperty(ref field, value); }

   // 直接绑定配置集合，不另存一份工位列表。
   /// <summary>
   /// 工位集合。
   /// </summary>
   public ObservableCollection<StationCondition>? Stations
   {
      get;
      private set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 当前工位。
   /// </summary>
   public StationCondition? CurrentStation
   {
      get;
      set
      {
         var previous = field;
         if (SetProperty(ref field, value))
         {
            if (value is not null && selection is not null) selection.StationId = value.Id;
            if (previous?.Info is { } oldInfo)
               PropertyChangedEventManager.RemoveHandler(oldInfo, OnStationInfoChanged, "");
            if (value?.Info is { } info)
               PropertyChangedEventManager.AddHandler(info, OnStationInfoChanged, "");
            RefreshHardware();
            RaisePropertyChanged(nameof(IsCommonPage));
            RaisePropertyChanged(nameof(HasStation));
            if (_initialized && !_changingStations)
               NavigateSelection();
         }
      }
   }

   /// <summary>
   /// 是否显示公共参数页。
   /// </summary>
   public bool IsCommonPage => CurrentStation is null;
   /// <summary>
   /// 是否具有工位。
   /// </summary>
   public bool HasStation => CurrentStation is not null;
   public bool ShowStationActions => false;
   public bool ShowStationDelete => false;

   /// <summary>
   /// 刷新硬件访问服务。
   /// </summary>
   private void RefreshHardware()
   {
      foreach (var summary in DeviceSummaries) summary.Dispose();
      DeviceSummaries.Clear();
      foreach (var binding in CurrentStation?.Info?.DeviceBindings ?? new()) DeviceSummaries.Add(new(binding, hardware));
   }

   /// <summary>
   /// 在工位信息变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnStationInfoChanged(object? sender, PropertyChangedEventArgs args)
   {
      if (args.PropertyName == nameof(StationInfo.DeviceBindings))
         RefreshHardware();
      MarkStationChanged();
   }

   /// <summary>
   /// 标记工位变更。
   /// </summary>
   private void MarkStationChanged()
   {
      _stationVersion++;
      HasStationChanges = true;
   }

   /// <summary>
   /// 在工位配置变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnStationConfigurationChanged(object? sender, Store.StationConfigurationChangedEventArgs args)
      => MarkStationChanged();

   /// <summary>
   /// 是否正在保存。
   /// </summary>
   public bool IsSaving
   {
      get;
      private set
      {
         if (SetProperty(ref field, value))
            SaveDataCommand.NotifyCanExecuteChanged();
      }
   }

   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   private bool CanEdit => _initialized && PermissionSession.Current.CanAccess(ApplicationPermissions.StationConfiguration);
   /// <summary>
   /// 是否允许保存。
   /// </summary>
   private bool CanSave => _initialized && !IsSaving && !_savePromptOpen && PermissionSession.Current.CanAccess(ApplicationPermissions.Parameters);

   /// <summary>
   /// 在页面加载后异步初始化内容。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private async Task LoadedAsync()
   {
      _viewLoaded = true;
      await InitializeWorkspaceAsync();
      RegionManager.UpdateRegions();
      NavigateSelection();
      await InitializeHardwareAsync();
   }

   internal async Task InitializeWorkspaceAsync()
   {
      try
      {
         context.BindHardware(hardware);
         await context.InitParam;
         if (!_initialized)
         {
            WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), OnAccessChanged);
            WeakEventManager<AppContext, Store.StationConfigurationChangedEventArgs>.AddHandler(
               context, nameof(context.StationConfigurationChanged), OnStationConfigurationChanged);
            WeakEventManager<AppContext, Store.ActiveModelChangedEventArgs>.AddHandler(
               context, nameof(context.ActiveModelChanged), OnActiveModelChanged);
            WeakEventManager<AppContext, Store.StationRemovedEventArgs>.AddHandler(
               context, nameof(context.StationRemoved), OnStationRemoved);
            Stations = context.Condition!.StationConditions;
            CurrentStation = Stations.FirstOrDefault(s => s.Id == selection?.StationId) ?? Stations.FirstOrDefault();
            HasStationChanges = context.HasUnsavedCondition;
            _initialized = true;
            AddStationCommand.NotifyCanExecuteChanged();
            ModifyStationCommand.NotifyCanExecuteChanged();
            DeleteStationCommand.NotifyCanExecuteChanged();
            SaveDataCommand.NotifyCanExecuteChanged();
         }
      }
      catch (Exception ex)
      {
         Growl.Error(new GrowlInfo { Message = BarChip.Language.LangService.Instance.Format("UiInitializationFailed0", BarChip.Language.LangService.Instance.TranslateMessage(ex.Message)), WaitTime = 2, ShowDateTime = true, FlowDirection = FlowDirection.RightToLeft, Token = "HomePage" });
      }
   }

   internal async Task InitializeHardwareAsync()
   {
      // Hardware lookup must not delay the first parameter page navigation.
      try { await hardware.InitializeAsync(); }
      catch (Exception ex)
      {
         Growl.Error(new GrowlInfo { Message = BarChip.Language.LangService.Instance.Format("UiFailedToReadHardwareCatalog0", BarChip.Language.LangService.Instance.TranslateMessage(ex.Message)), Token = "HomePage", ShowCloseButton = true });
      }
   }

   /// <summary>
   /// 在当前测试型号变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnActiveModelChanged(object? sender, Store.ActiveModelChangedEventArgs args)
   {
      if (!_initialized) return;
      _changingStations = true;
      try
      {
         CurrentStation = null;
         Stations = context.Condition!.StationConditions;
         if (selection?.StationId is { } oldId && Stations.All(s => s.Id != oldId)) selection.StationId = null;
         CurrentStation = Stations.FirstOrDefault(s => s.Id == selection?.StationId) ?? Stations.FirstOrDefault();
         _stationVersion = 0;
         HasStationChanges = context.HasUnsavedCondition;
      }
      finally { _changingStations = false; }
      foreach (var name in new[] { RegionConstant.TestSettingContentRegion, RegionConstant.ConditionRegion })
         if (manager.Regions.ContainsRegionWithName(name)) manager.Regions[name].NavigationService.Journal.Clear();
      NavigateSelection();
   }

   /// <summary>
   /// 添加工位。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private async Task AddStationAsync()
   {
      var info = await Dialog.Show<StationInfoView>(token: "HomePage")
         .Initialize<StationInfoViewModel>(vm => vm.Initialize(new StationInfoBase
         {
            Description = BarChip.Language.LangService.Instance.Format("UiStation02", Stations!.Count + 1),
            Prefix = "",
            Index = Stations.Select(station => station.Info!.Index).DefaultIfEmpty(-1).Max() + 1
         }, hardware)).GetResultAsync<StationInfoBase?>();
      if (info is not null)
         AddStation(info);
   }

   /// <summary>
   /// 添加工位。
   /// </summary>
   /// <param name="info">描述信息。</param>
   /// <returns>指定工位的测试条件。</returns>
   internal StationCondition AddStation(StationInfoBase info)
   {
      var station = new StationCondition { Id = Guid.NewGuid(), Info = mapper.Map<StationInfo>(info) };
      Stations!.Add(station);
      context.NotifyStationConfigurationChanged(station.Id);
      CurrentStation = station;
      MarkStationChanged();
      return station;
   }

   /// <summary>
   /// 打开并保存当前工位的信息修改。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private async Task ModifyStationAsync(StationCondition? station)
   {
      if (station is null || Stations?.Contains(station) != true)
         return;
      var info = await Dialog.Show<StationInfoView>(token: "HomePage")
         .Initialize<StationInfoViewModel>(vm => vm.Initialize(mapper.Map<StationInfoBase>(station.Info), hardware,
            key => station.FlowConfiguration?.Nodes.Where(n => BarChip.Flow.StationDeviceUsage.Find(n).Any(r => r.Key == key))
               .Select(n => n.Name).Distinct().ToArray() ?? Array.Empty<string>()))
         .GetResultAsync<StationInfoBase?>();
      if (info is not null)
         UpdateStation(station, info);
   }

   /// <summary>
   /// 更新工位。
   /// </summary>
   /// <param name="station">工位。</param>
   /// <param name="info">描述信息。</param>
   internal void UpdateStation(StationCondition station, StationInfoBase info)
   {
      if (Stations?.Contains(station) != true || station.Info is not { } saved)
         return;
      if (saved.Description == info.Description && saved.Prefix == info.Prefix && saved.Index == info.Index
          && saved.DeviceBindings.SequenceEqual(info.DeviceBindings))
         return;
      mapper.Map(info, saved); // 更新工位信息和硬件引用，保留对象、稳定 ID 和条件参数。
      context.NotifyStationConfigurationChanged(station.Id);
      MarkStationChanged();
   }

   /// <summary>
   /// 删除工位。
   /// </summary>
   /// <param name="station">工位。</param>
   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void DeleteStation(StationCondition? station)
   {
      if (station is null || Stations?.Contains(station) != true)
         return;
      Growl.Ask(new GrowlInfo
      {
         Message = BarChip.Language.LangService.Instance.Format("UiDelete02", station.Info?.Description),
         CancelStr = BarChip.Language.LangService.Instance.GetValue("UiNo"),
         ConfirmStr = BarChip.Language.LangService.Instance.GetValue("UiYes"),
         Token = "HomePage",
         ActionBeforeClose = confirmed =>
         {
            if (confirmed)
               RemoveStation(station);
            return true;
         }
      });
   }

   /// <summary>
   /// 移除工位。
   /// </summary>
   /// <param name="station">工位。</param>
   internal void RemoveStation(StationCondition station)
   {
      if (Stations is null || !Stations.Contains(station))
         return;
      var index = Stations.IndexOf(station);
      var wasCurrent = ReferenceEquals(CurrentStation, station);
      var previousSelection = CurrentStation;
      _changingStations = true;
      try
      {
         // 通知所有已加载子页清除引用，包括当前不在可视树中的页面。
         context.RemoveStation(station);
         MarkStationChanged();
         CurrentStation = wasCurrent
            ? (Stations.Count == 0 ? null : Stations[Math.Min(index, Stations.Count - 1)])
            : previousSelection;
      }
      finally
      {
         _changingStations = false;
      }
      if (wasCurrent)
         NavigateSelection();
      foreach (var name in new[] { RegionConstant.TestSettingContentRegion, RegionConstant.ConditionRegion })
      {
         if (manager.Regions.ContainsRegionWithName(name))
            manager.Regions[name].NavigationService.Journal.Clear();
      }
   }

   /// <summary>
   /// 保存运行数据。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSave))]
   private void SaveData()
   {
      _savePromptOpen = true;
      SaveDataCommand.NotifyCanExecuteChanged();
      Growl.Ask(new GrowlInfo
      {
         Message = LangService.Instance.GetValue("TsvSaveTip"),
         ConfirmStr = LangService.Instance.GetValue("TsvSure"),
         CancelStr = LangService.Instance.GetValue("TsvCancel"),
         Token = "HomePage",
         ActionBeforeClose = confirmed =>
         {
            _savePromptOpen = false;
            if (confirmed)
               _ = SaveParametersAsync();
            SaveDataCommand.NotifyCanExecuteChanged();
            return true;
         }
      });
   }

   /// <summary>
   /// 保存配置参数。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   internal async Task SaveParametersAsync()
   {
      if (!PermissionSession.Current.CanAccess(ApplicationPermissions.Parameters)) return;
      if (IsSaving || !_initialized)
         return;
      IsSaving = true;
      string message;
      try
      {
         context.PrepareConditionDrafts();
         var version = _stationVersion;
         var success = await context.SaveAsync();
         if (success) await context.SavePendingModelDraftsAsync();
         if (success && version == _stationVersion) HasStationChanges = false;
         message = success ? BarChip.Language.LangService.Instance.GetValue("UiSavedSuccessfully") : BarChip.Language.LangService.Instance.GetValue("UiSaveFailedCheckFileAccessChangesAreRetainedIn");
         Growl.Info(new GrowlInfo { Message = message, ShowDateTime = true, ShowCloseButton = true, Token = "HomePage", WaitTime = 2 });
      }
      catch (Exception ex)
      {
         message = BarChip.Language.LangService.Instance.Format("UiSaveFailed0", BarChip.Language.LangService.Instance.TranslateMessage(ex.Message));
         Growl.Error(new GrowlInfo { Message = message, ShowDateTime = true, ShowCloseButton = true, Token = "HomePage", WaitTime = 2 });
      }
      finally
      {
         IsSaving = false;
      }
   }

   /// <summary>
   /// 将当前工位参数传入条件页导航。
   /// </summary>
   /// <param name="viewName">Prism 导航页面名称。</param>
   [RelayCommand]
   private void NavigateConditionRegion(string? viewName)
   {
      if (viewName != nameof(CommonParamView))
         return;
      if (CurrentStation is null)
         NavigateSelection();
      else
         CurrentStation = null;
   }

   /// <summary>
   /// 导航到当前选中的工位或公共参数页。
   /// </summary>
   private void NavigateSelection()
   {
      if (!_initialized || !_viewLoaded)
         return;
      moduleLoader.Load(PrismModuleNames.ConditionNavigationModule);
      var target = CurrentStation is null ? nameof(CommonParamView) : nameof(ConditionBaseView);
      if (!PermissionSession.Current.CanNavigate(target))
      {
         if (PermissionSession.Current.CanAccess(ApplicationPermissions.CommonParameters) && CurrentStation is not null) { CurrentStation = null; return; }
         if (PermissionSession.Current.CanAccess(ApplicationPermissions.StationParameters) && CurrentStation is null && Stations?.FirstOrDefault() is { } first) { CurrentStation = first; return; }
         if (manager.Regions.ContainsRegionWithName(RegionConstant.TestSettingContentRegion))
            foreach (var view in manager.Regions[RegionConstant.TestSettingContentRegion].ActiveViews.ToArray()) manager.Regions[RegionConstant.TestSettingContentRegion].Deactivate(view);
         return;
      }
      var parameters = CurrentStation is null ? new NavigationParameters() : StationNavigation.For(CurrentStation.Id);
      manager.RequestNavigate(RegionConstant.TestSettingContentRegion, target, result =>
      {
         var message = result.Result != true ? BarChip.Language.LangService.Instance.Format("UiNavigationFailed0", result.Error?.Message ?? BarChip.Language.LangService.Instance.GetValue("UiCannotOpenSettings")) : null;
         if (result.Result != true)
            Growl.Error(new GrowlInfo { Message = message, ShowDateTime = true, ShowCloseButton = true, Token = "HomePage", WaitTime = 2 });
      }, parameters);
   }
   /// <summary>
   /// 在权限变化后刷新可见内容和命令状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnAccessChanged(object? sender, EventArgs e)
   {
      AddStationCommand.NotifyCanExecuteChanged(); ModifyStationCommand.NotifyCanExecuteChanged(); DeleteStationCommand.NotifyCanExecuteChanged(); SaveDataCommand.NotifyCanExecuteChanged();
      if (_viewLoaded) NavigateSelection();
   }
   /// <summary>
   /// 在页面卸载时清理订阅和临时状态。
   /// </summary>
   [RelayCommand] private void Unloaded() => _viewLoaded = false;

   [RelayCommand]
   private void OpenStationConfiguration()
   {
      if (!PermissionSession.Current.CanNavigate(nameof(StationConfigurationView))) return;
      var parameters = CurrentStation is { } station ? StationNavigation.For(station.Id) : new NavigationParameters();
      manager.RequestNavigate(RegionConstant.MainRegion, nameof(StationConfigurationView), parameters);
   }

   public bool IsNavigationTarget(NavigationContext navigationContext) => true;
   public void OnNavigatedTo(NavigationContext navigationContext)
   {
      if (navigationContext.Parameters.TryGetValue<Guid>("StationId", out var id))
      {
         if (selection is not null) selection.StationId = id;
         if (_initialized) CurrentStation = Stations?.FirstOrDefault(s => s.Id == id) ?? Stations?.FirstOrDefault();
      }
   }
   public void OnNavigatedFrom(NavigationContext navigationContext) => _viewLoaded = false;

   private void OnStationRemoved(object? sender, Store.StationRemovedEventArgs args)
   {
      if (!_changingStations && CurrentStation?.Id == args.StationId) CurrentStation = Stations?.FirstOrDefault();
      if (selection?.StationId == args.StationId) selection.StationId = null;
   }
}
