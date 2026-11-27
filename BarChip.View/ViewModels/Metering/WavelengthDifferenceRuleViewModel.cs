using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace BarChip.View.ViewModels.Metering;

/// <summary>直接编辑工位规则。下拉选择使用原有测试点的名称和身份。</summary>
public sealed partial class WavelengthDifferenceRuleViewModel(
   SpectralCondition condition, WavelengthDifferenceRule model,
   ObservableCollection<MeteringPointViewModel> points, Action changed) : LocalizedBindableBase
{
   public WavelengthDifferenceRule Model { get; } = model;
   public ObservableCollection<MeteringPointViewModel> Points { get; } = points;

   public string Name
   {
      get => Model.Name ?? "";
      set
      {
         if (value == Model.Name) return;
         Model.Name = value;
         RaisePropertyChanged();
         changed();
      }
   }

   public bool IsEnabled
   {
      get => Model.IsEnabled;
      set
      {
         if (value == Model.IsEnabled) return;
         Model.IsEnabled = value;
         RaisePropertyChanged();
         changed();
      }
   }

   public MeteringPointViewModel? MinuendPoint
   {
      get => FindPoint(Model.MinuendPointId);
      set
      {
         // 集合删除或重排时 ComboBox 可能清空选中项。保留原引用供校验和重新选点。
         if (value is null || value.Model.PointId == Model.MinuendPointId) return;
         Model.MinuendPointId = value.Model.PointId;
         RaisePropertyChanged();
         changed();
      }
   }

   public MeteringPointViewModel? SubtrahendPoint
   {
      get => FindPoint(Model.SubtrahendPointId);
      set
      {
         if (value is null || value.Model.PointId == Model.SubtrahendPointId) return;
         Model.SubtrahendPointId = value.Model.PointId;
         RaisePropertyChanged();
         changed();
      }
   }

   public bool CanSwap => IsEnabled && MinuendPoint is not null && SubtrahendPoint is not null;

   [LocalizedProperty]
   public string? NameError => ErrorFor(WavelengthDifferenceRuleError.NameRequired, WavelengthDifferenceRuleError.DuplicateName);
   [LocalizedProperty]
   public string? MinuendError => ErrorFor(WavelengthDifferenceRuleError.MinuendRequired);
   [LocalizedProperty]
   public string? SubtrahendError => ErrorFor(WavelengthDifferenceRuleError.SubtrahendRequired, WavelengthDifferenceRuleError.SamePoint);

   private MeteringPointViewModel? FindPoint(Guid? id) => Points.FirstOrDefault(point => point.Model.PointId == id);

   private string? ErrorFor(WavelengthDifferenceRuleError first, WavelengthDifferenceRuleError? second = null)
   {
      foreach (var error in condition.GetWavelengthDifferenceRuleErrors(Model))
         if (error == first || error == second)
            return LangService.Instance.GetValue($"UiWavelengthRule{error}");
      return null;
   }

   internal void RefreshValidation()
   {
      RaisePropertyChanged(nameof(NameError));
      RaisePropertyChanged(nameof(MinuendError));
      RaisePropertyChanged(nameof(SubtrahendError));
      RaisePropertyChanged(nameof(CanSwap));
   }

   internal void RefreshPoints()
   {
      RaisePropertyChanged(nameof(MinuendPoint));
      RaisePropertyChanged(nameof(SubtrahendPoint));
      RefreshValidation();
   }

   [RelayCommand]
   private void SwapPoints()
   {
      if (!CanSwap) return;
      (Model.MinuendPointId, Model.SubtrahendPointId) = (Model.SubtrahendPointId, Model.MinuendPointId);
      RefreshPoints();
      changed();
   }
}
