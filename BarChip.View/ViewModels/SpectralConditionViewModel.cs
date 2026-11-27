using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;
using BarChip.View.Uc.UcMetering.ViewModels;
using BarChip.View.ViewModels.Metering;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using Prism.Regions;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 编辑当前工位的光谱参数和测试点。
/// </summary>
/// <param name="context">应用型号与测试参数上下文。</param>
public partial class SpectralConditionViewModel(AppContext context) : StationPageViewModel(context)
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

   public MeteringPointViewModel? EditingPoint
   {
      get;
      private set
      {
         if (ReferenceEquals(field, value))
            return;
         if (field is { IsDraft: true } draft)
            draft.Dispose();
         SetProperty(ref field, value);
         RaisePropertyChanged(nameof(IsAddingPoint));
      }
   }

   public bool IsAddingPoint => EditingPoint is { IsDraft: true };

   public bool IsPointEditorOpen
   {
      get;
      set
      {
         if (SetProperty(ref field, value) && !value && IsAddingPoint)
            EditingPoint = null;
      }
   }

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station)
   {
      IsPointEditorOpen = false;
      EditingPoint = null;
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
      if (EditingPoint is { IsDraft: false } point && !point.Group.Points.Contains(point))
      {
         IsPointEditorOpen = false;
         EditingPoint = null;
      }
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

   public override void OnNavigatedFrom(NavigationContext navigationContext) => ClosePointEditor();

   [RelayCommand]
   private void AddPoint()
   {
      if (SpectralMetering is not { } points || points.Modes.FirstOrDefault() is not { } mode)
         return;
      EditingPoint = points.CreatePointDraft(mode);
      IsPointEditorOpen = true;
   }

   [RelayCommand]
   private void ConfirmAddPoint()
   {
      if (!IsPointEditorOpen || EditingPoint is not { IsDraft: true } draft || SpectralMetering != draft.Group)
         return;
      draft.Group.CommitPointDraft(draft);
      ClosePointEditor();
   }

   [RelayCommand]
   private void OpenPointEditor(MeteringPointViewModel? point)
   {
      if (point is null || SpectralMetering is not { } points || !points.Points.Contains(point))
         return;
      points.SelectedPoint = point;
      EditingPoint = point;
      IsPointEditorOpen = true;
   }

   [RelayCommand]
   private void ClosePointEditor() => IsPointEditorOpen = false;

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

      var language = BarChip.Language.LangService.Instance;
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
