using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;
using System.ComponentModel;
using System.Globalization;

namespace BarChip.View.ViewModels.Metering;

/// <summary>列表和详情共用同一配置点；包装器自身不参与保存。</summary>
public sealed class MeteringPointViewModel : LocalizedBindableBase, IDisposable
{
   public MeteringPointViewModel(MeteringGroupViewModel group, ConditionBaseItem model)
      : this(group, model, isDraft: false) { }

   internal MeteringPointViewModel(MeteringGroupViewModel group, ConditionBaseItem model, bool isDraft)
   {
      Group = group;
      Model = model;
      IsDraft = isDraft;
      Model.PropertyChanged += OnModelChanged;
   }

   public MeteringGroupViewModel Group { get; }
   internal bool IsDraft { get; }
   public ConditionBaseItem Model { get; private set; }
   public string? Name { get => Model.Name; set => Model.Name = value; }
   public int Index { get => Model.Index; set => Group.ChangeIndex(this, value); }
   public bool CanMoveUp => Index > 0;
   public bool CanMoveDown => Index < Group.Count - 1;
   public double CompensationGain
   {
      get => Model.Compensation.Gain;
      set => Model.Compensation = Model.Compensation with { Gain = RequireFinite(value) };
   }

   public double CompensationOffset
   {
      get => Model.Compensation.Offset;
      set => Model.Compensation = Model.Compensation with { Offset = RequireFinite(value) };
   }


   public AddFunItem? Mode
   {
      get => Group.Modes.FirstOrDefault(mode => mode.AddMode == Model.AddFunItem?.AddMode);
      set { if (value is not null) Group.ChangeMode(this, value); }
   }

   [LocalizedProperty] public string ConditionText => LangService.Instance.TranslateDisplay(Model.AddFunItem?.Description ?? "—");
   [LocalizedProperty] public string AlgorithmText => Group.AlgorithmText;
   [LocalizedProperty]
   public string CompensationFormula => LangService.Instance.Format("MeteringCompensationFormula",
      CompensationGain, CompensationOffset < 0 ? "−" : "+", Math.Abs(CompensationOffset));
   public string CompensationText => $"{CompensationGain:G} / {CompensationOffset:G}";

   public string Unit => Model.AddFunItem?.AddMode switch
   {
      FuncAddMode.SpecifiedPower or FuncAddMode.SpecifiedPowerRange => "mW",
      FuncAddMode.SpecifiedVoltage => "V",
      _ => "mA"
   };

   public string ValueText => Model switch
   {
      ExtendConditionItem range => $"{Value(range.Start, range.IthStartEnable)} ~ {Value(range.End, range.IthEndEnable)}",
      SimpleConditionItem range => $"{Value(range.Start)} ~ {Value(range.End)}",
      SpectralPointCondition spectral => Value(spectral.Value, spectral.UsesIth),
      SingleConditionWithIth single => Value(single.Value, single.IthEnable),
      CustomConditionItem single => Value(single.Value),
      _ => "—"
   };

   public string ValueWithUnit => $"{ValueText} {Unit}";

   private static string Value(double? number, bool ith = false)
   {
      var text = number?.ToString("G", CultureInfo.CurrentCulture) ?? "—";
      return ith ? "Ith" + (number >= 0 ? "+" : "") + text : text;
   }

   private static double RequireFinite(double value) => double.IsFinite(value) ? value
      : throw new ArgumentException(LangService.Instance.GetValue("MeteringCompensationFiniteValue"));

   internal void ReplaceModel(ConditionBaseItem replacement)
   {
      Model.PropertyChanged -= OnModelChanged;
      Model = replacement;
      Model.PropertyChanged += OnModelChanged;
      RaisePropertyChanged(nameof(Model));
      RefreshCompensation();
      RaisePropertyChanged(nameof(Name));
      RaisePropertyChanged(nameof(Mode));
      RaisePropertyChanged(nameof(ConditionText));
      RaisePropertyChanged(nameof(ValueText));
      RaisePropertyChanged(nameof(ValueWithUnit));
      RaisePropertyChanged(nameof(Unit));
      RefreshOrder();
   }

   internal void RefreshOrder()
   {
      RaisePropertyChanged(nameof(Index));
      RaisePropertyChanged(nameof(CanMoveUp));
      RaisePropertyChanged(nameof(CanMoveDown));
   }

   internal void RefreshAlgorithm() => RaisePropertyChanged(nameof(AlgorithmText));

   private void RefreshCompensation()
   {
      RaisePropertyChanged(nameof(CompensationGain));
      RaisePropertyChanged(nameof(CompensationOffset));
      RaisePropertyChanged(nameof(CompensationFormula));
      RaisePropertyChanged(nameof(CompensationText));
   }

   private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName == nameof(ConditionBaseItem.Name))
         RaisePropertyChanged(nameof(Name));
      else if (e.PropertyName == nameof(ConditionBaseItem.Index))
         RefreshOrder();
      else if (e.PropertyName == nameof(ConditionBaseItem.Compensation))
      {
         RefreshCompensation();
         if (!IsDraft)
            Group.NotifyPointChanged();
      }
      else
      {
         RaisePropertyChanged(nameof(ValueText));
         RaisePropertyChanged(nameof(ValueWithUnit));
         if (e.PropertyName == nameof(ConditionBaseItem.AddFunItem))
         {
            RaisePropertyChanged(nameof(Mode));
            RaisePropertyChanged(nameof(ConditionText));
            RaisePropertyChanged(nameof(Unit));
         }
      }
   }

   public void Dispose() => Model.PropertyChanged -= OnModelChanged;
}
