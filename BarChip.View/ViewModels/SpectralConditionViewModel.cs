using BarChip.Common.Models.Conditions;
using BarChip.Common.Models;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Services.Devices;
using BarChip.View.Uc.UcMetering.ViewModels;
using BarChip.View.ViewModels.Metering;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using HandyControl.Tools.Extension;
using BarChip.View.Views;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 编辑当前工位的光谱参数和测试点。
/// </summary>
/// <param name="context">应用型号与测试参数上下文。</param>
/// <param name="hardware">已保存的硬件配置。</param>
public partial class SpectralConditionViewModel(AppContext context, HardwareService hardware) : StationPageViewModel(context)
{
   /// <summary>
   /// 当前工位保存的光谱配置。
   /// </summary>
   public SpectralCondition? Parameters => Station?.SpectralCondition;

   public bool HasStation => Station is not null;

   public ObservableCollection<WavelengthDifferenceRuleViewModel> WavelengthDifferenceRules { get; } = [];

   /// <summary>
   /// 光谱计量配置。
   /// </summary>
   public MeteringGroupViewModel? SpectralMetering
   {
      get;
      private set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station)
   {
      WavelengthDifferenceRules.Clear();
      if (SpectralMetering is { } previous)
      {
         previous.Points.CollectionChanged -= OnPointsChanged;
         previous.Dispose();
      }

      // 参数表单和测试点编辑器共用工位持有的光谱条件。
      SpectralMetering = null;
      if (station is not null)
      {
         var parameters = station.SpectralCondition ??= new SpectralCondition();
         var points = new MeteringGroupViewModel(new SpectralMeteringViewModel(parameters), "UiOsaTestPointConditions", "OSA",
            pointChanged: () => Context.NotifyStationConfigurationChanged(station.Id), usesFixedIndexes: true);
         points.Points.CollectionChanged += OnPointsChanged;
         SpectralMetering = points;
         foreach (var rule in parameters.WavelengthDifferenceRules)
            WavelengthDifferenceRules.Add(new(parameters, rule, points.Points, OnWavelengthRulesChanged));
      }
      RaisePropertyChanged(nameof(Parameters));
      RaisePropertyChanged(nameof(HasStation));
   }

   private void OnPointsChanged(object? sender, NotifyCollectionChangedEventArgs e)
   {
      foreach (var rule in WavelengthDifferenceRules)
         rule.RefreshPoints();
   }

   private void OnWavelengthRulesChanged()
   {
      foreach (var rule in WavelengthDifferenceRules)
         rule.RefreshValidation();
      if (Station is { } station)
         Context.NotifyStationConfigurationChanged(station.Id);
   }

   [RelayCommand]
   private void AddWavelengthDifferenceRule()
   {
      if (Parameters is not { } parameters || SpectralMetering is not { } points)
         return;
      var names = parameters.WavelengthDifferenceRules.Select(rule => rule.Name?.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
      var suffix = 1;
      while (names.Contains($"DCwl{suffix}")) suffix++;
      var rule = new WavelengthDifferenceRule { Name = $"DCwl{suffix}" };
      parameters.WavelengthDifferenceRules.Add(rule);
      WavelengthDifferenceRules.Add(new(parameters, rule, points.Points, OnWavelengthRulesChanged));
      OnWavelengthRulesChanged();
   }

   [RelayCommand]
   private void DeleteWavelengthDifferenceRule(WavelengthDifferenceRuleViewModel? row)
   {
      if (row is null || Parameters is not { } parameters || !WavelengthDifferenceRules.Remove(row))
         return;
      parameters.WavelengthDifferenceRules.Remove(row.Model);
      OnWavelengthRulesChanged();
   }

   [RelayCommand]
   private async Task AddPointAsync()
   {
      if (SpectralMetering is not { } points || points.Modes.FirstOrDefault() is not { } mode)
         return;
      await ShowPointEditorAsync(points, points.CreatePointDraft(mode), null);
   }

   [RelayCommand]
   private Task EditPointAsync(MeteringPointViewModel? point)
   {
      if (point is null || SpectralMetering is not { } points || !points.Points.Contains(point))
         return Task.CompletedTask;

      points.SelectedPoint = point;
      var draft = new MeteringPointViewModel(points, CloneSpectralPoint(point.Model), isDraft: true);
      return ShowPointEditorAsync(points, draft, point);
   }

   private async Task ShowPointEditorAsync(MeteringGroupViewModel points, MeteringPointViewModel draft,
      MeteringPointViewModel? original)
   {
      try
      {
         var driverType = await GetSpectrometerDriverTypeAsync();
         if (!ReferenceEquals(SpectralMetering, points))
            return;
         var viewModel = new SpectralPointEditorDialogViewModel(draft, original is null, driverType);
         var dialog = new SpectralPointEditorDialogView { DataContext = viewModel };
         if (!await Dialog.Show(dialog, "HomePage").GetResultAsync<bool>() || !ReferenceEquals(SpectralMetering, points))
            return;

         if (original is null)
            points.CommitPointDraft(draft);
         else
            points.CommitPointEditDraft(original, draft);
      }
      finally
      {
         draft.Dispose();
      }
   }

   private async Task<Type?> GetSpectrometerDriverTypeAsync()
   {
      var bindings = Station?.Info?.DeviceBindings.Where(binding => binding.Kind == StationDeviceKinds.Spectrometer).ToArray();
      // 只有唯一绑定时才能确定当前配置使用哪种灵敏度参数。
      if (bindings is not { Length: 1 })
         return null;

      await hardware.InitializeAsync();
      var device = hardware.Devices.FirstOrDefault(device => device.Id == bindings[0].DeviceId);
      return HardwareModelCatalog.BuiltIn.Find(device?.ModelId, StationDeviceKinds.Spectrometer)?.DriverType;
   }

   private static SpectralPointCondition CloneSpectralPoint(ConditionBaseItem source)
   {
      var point = (SpectralPointCondition)source;
      return new SpectralPointCondition
      {
         PointId = point.PointId,
         Name = point.Name,
         Index = point.Index,
         ShowIndex = point.ShowIndex,
         AddFunItem = point.AddFunItem,
         Compensation = point.Compensation,
         Value = point.Value,
         IthEnable = point.IthEnable,
         UseCenterWavelength = point.UseCenterWavelength,
         CenterWavelength = point.CenterWavelength,
         UseSpan = point.UseSpan,
         Span = point.Span,
         UseResolution = point.UseResolution,
         Resolution = point.Resolution,
         UseSensitivity = point.UseSensitivity,
         Sensitivity = point.Sensitivity,
         VideoBandwidthHz = point.VideoBandwidthHz,
         UseEaVoltage = point.UseEaVoltage,
         EaVoltage = point.EaVoltage
      };
   }

   [RelayCommand]
   private void DeletePoint(MeteringPointViewModel? point)
   {
      if (point is null || point.Group != SpectralMetering)
         return;
      var references = WavelengthDifferenceRules.Count(rule => rule.Model.References(point.Model.PointId));
      if (references == 0)
      {
         point.Group.Remove(point);
         return;
      }

      var language = Language.LangService.Instance;
      Growl.Ask(new GrowlInfo
      {
         Token = "HomePage",
         Message = language.Format("UiWavelengthRuleDeleteReferencedPoint", point.Name, references),
         ConfirmStr = language.GetValue("CsvTemplateDelete"),
         CancelStr = language.GetValue("DbCancel"),
         ActionBeforeClose = confirmed =>
         {
            if (confirmed && point.Group == SpectralMetering)
               point.Group.Remove(point);
            return true;
         }
      });
   }
}
