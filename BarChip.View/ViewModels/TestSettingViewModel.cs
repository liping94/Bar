using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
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

public partial class TestSettingViewModel(
   IRegionManager manager, IMapper mapper,
   OnDemandModuleLoader moduleLoader, AppContext context, HardwareService hardware) : BindableBase
{
   private bool _initialized;
   private bool _changingStations;
   private bool _savePromptOpen;
   private long _stationVersion;

   public HardwarePickerViewModel SourceMeter { get; } = new(hardware, HardwareKind.SourceMeter);
   public HardwarePickerViewModel Spectrometer { get; } = new(hardware, HardwareKind.Spectrometer);
   public HardwarePickerViewModel MotionController { get; } = new(hardware, HardwareKind.MotionController);
   public ObservableCollection<StationDeviceSummaryViewModel> DeviceSummaries { get; } = new();
   public bool HasStationChanges { get; private set => SetProperty(ref field, value); }

   // 直接绑定配置集合，不另存一份工位列表。
   public ObservableCollection<StationCondition>? Stations
   {
      get;
      private set => SetProperty(ref field, value);
   }

   public StationCondition? CurrentStation
   {
      get;
      set
      {
         var previous = field;
         if (SetProperty(ref field, value))
         {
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

   public bool IsCommonPage => CurrentStation is null;
   public bool HasStation => CurrentStation is not null;

   private void RefreshHardware()
   {
      SourceMeter.Select(CurrentStation?.Info?.SourceMeterId);
      Spectrometer.Select(CurrentStation?.Info?.SpectrometerId);
      MotionController.Select(CurrentStation?.Info?.MotionControllerId);
      foreach (var summary in DeviceSummaries) summary.Dispose();
      DeviceSummaries.Clear();
      foreach (var binding in CurrentStation?.Info?.DeviceBindings ?? new()) DeviceSummaries.Add(new(binding, hardware));
   }

   private void OnStationInfoChanged(object? sender, PropertyChangedEventArgs args)
   {
      if (args.PropertyName is nameof(StationInfo.DeviceBindings) or nameof(StationInfo.SourceMeterId) or nameof(StationInfo.SpectrometerId) or nameof(StationInfo.MotionControllerId))
         RefreshHardware();
      MarkStationChanged();
   }

   private void MarkStationChanged()
   {
      _stationVersion++;
      HasStationChanges = true;
   }

   private void OnStationConfigurationChanged(object? sender, Store.StationConfigurationChangedEventArgs args)
      => MarkStationChanged();

   public bool IsSaving
   {
      get;
      private set
      {
         if (SetProperty(ref field, value))
            SaveDataCommand.NotifyCanExecuteChanged();
      }
   }

   private bool CanEdit => _initialized;
   private bool CanSave => _initialized && !IsSaving && !_savePromptOpen;

   [RelayCommand]
   private async Task LoadedAsync()
   {
      try
      {
         await context.InitParam;
         if (!_initialized)
         {
            WeakEventManager<AppContext, Store.StationConfigurationChangedEventArgs>.AddHandler(
               context, nameof(context.StationConfigurationChanged), OnStationConfigurationChanged);
            WeakEventManager<AppContext, Store.ActiveModelChangedEventArgs>.AddHandler(
               context, nameof(context.ActiveModelChanged), OnActiveModelChanged);
            Stations = context.Condition!.StationConditions;
            CurrentStation = Stations.FirstOrDefault();
            _initialized = true;
            AddStationCommand.NotifyCanExecuteChanged();
            ModifyStationCommand.NotifyCanExecuteChanged();
            DeleteStationCommand.NotifyCanExecuteChanged();
            SaveDataCommand.NotifyCanExecuteChanged();
         }
         RegionManager.UpdateRegions();
         NavigateSelection();
         // 硬件目录读取失败不阻止现有参数页使用，也不清空已经保存的引用。
         try { await hardware.InitializeAsync(); }
         catch (Exception ex)
         {
            Growl.Error(new GrowlInfo { Message = $"硬件目录读取失败：{ex.Message}", Token = "HomePage", ShowCloseButton = true });
         }
      }
      catch (Exception ex)
      {
         Growl.Error(new GrowlInfo { Message = $"初始化失败：{ex.Message}", WaitTime = 2, ShowDateTime = true, FlowDirection = FlowDirection.RightToLeft, Token = "HomePage" });
      }
   }

   private void OnActiveModelChanged(object? sender, Store.ActiveModelChangedEventArgs args)
   {
      if (!_initialized) return;
      _changingStations = true;
      try
      {
         CurrentStation = null;
         Stations = context.Condition!.StationConditions;
         CurrentStation = Stations.FirstOrDefault();
         _stationVersion = 0;
         HasStationChanges = false;
      }
      finally { _changingStations = false; }
      foreach (var name in new[] { RegionConstant.TestSettingContentRegion, RegionConstant.ConditionRegion })
         if (manager.Regions.ContainsRegionWithName(name)) manager.Regions[name].NavigationService.Journal.Clear();
      NavigateSelection();
   }

   [RelayCommand(CanExecute = nameof(CanEdit))]
   private async Task AddStationAsync()
   {
      var info = await Dialog.Show<StationInfoView>(token: "HomePage")
         .Initialize<StationInfoViewModel>(vm => vm.Initialize(new StationInfoBase
         {
            Description = $"工位{Stations!.Count + 1}",
            Prefix = "",
            Index = Stations.Select(station => station.Info!.Index).DefaultIfEmpty(-1).Max() + 1
         }, hardware)).GetResultAsync<StationInfoBase?>();
      if (info is not null)
         AddStation(info);
   }

   internal StationCondition AddStation(StationInfoBase info)
   {
      var station = new StationCondition { Id = Guid.NewGuid(), Info = mapper.Map<StationInfo>(info) };
      Stations!.Add(station);
      CurrentStation = station;
      MarkStationChanged();
      return station;
   }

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

   internal void UpdateStation(StationCondition station, StationInfoBase info)
   {
      if (Stations?.Contains(station) != true || station.Info is not { } saved)
         return;
      if (saved.Description == info.Description && saved.Prefix == info.Prefix && saved.Index == info.Index
          && saved.DeviceBindings.SequenceEqual(info.DeviceBindings))
         return;
      mapper.Map(info, saved); // 更新工位信息和硬件引用，保留对象、稳定 ID 和条件参数。
      MarkStationChanged();
   }

   [RelayCommand(CanExecute = nameof(CanEdit))]
   private void DeleteStation(StationCondition? station)
   {
      if (station is null || Stations?.Contains(station) != true)
         return;
      Growl.Ask(new GrowlInfo
      {
         Message = $"确认删除 [{station.Info?.Description}]?",
         CancelStr = "否",
         ConfirmStr = "是",
         Token = "HomePage",
         ActionBeforeClose = confirmed =>
         {
            if (confirmed)
               RemoveStation(station);
            return true;
         }
      });
   }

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
         Token = "TestSetting",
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

   internal async Task SaveParametersAsync()
   {
      if (IsSaving || !_initialized)
         return;
      IsSaving = true;
      string message;
      try
      {
         var version = _stationVersion;
         var success = await context.SaveAsync();
         if (success && version == _stationVersion) HasStationChanges = false;
         message = success ? "保存成功" : "保存失败，请检查文件写入。修改仍保留在内存中。";
         Growl.Info(new GrowlInfo { Message = message, ShowDateTime = true, ShowCloseButton = true, Token = "HomePage", WaitTime = 2 });
      }
      catch (Exception ex)
      {
         message = $"保存失败：{ex.Message}";
         Growl.Error(new GrowlInfo { Message = message, ShowDateTime = true, ShowCloseButton = true, Token = "HomePage", WaitTime = 2 });
      }
      finally
      {
         IsSaving = false;
      }
   }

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

   private void NavigateSelection()
   {
      if (!_initialized)
         return;
      moduleLoader.Load(PrismModuleNames.ConditionNavigationModule);
      var target = CurrentStation is null ? nameof(CommonParamView) : nameof(ConditionBaseView);
      var parameters = CurrentStation is null ? new NavigationParameters() : StationNavigation.For(CurrentStation.Id);
      manager.RequestNavigate(RegionConstant.TestSettingContentRegion, target, result =>
      {
         var message = result.Result != true ? $"导航失败：{result.Error?.Message ?? "无法打开设置页面。"}" : null;
         if (result.Result != true)
            Growl.Error(new GrowlInfo { Message = message, ShowDateTime = true, ShowCloseButton = true, Token = "HomePage", WaitTime = 2 });
      }, parameters);
   }
}
