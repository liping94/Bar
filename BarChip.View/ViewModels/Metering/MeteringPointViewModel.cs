using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.Share.Localization;
using System.ComponentModel;
using System.Globalization;

namespace BarChip.View.ViewModels.Metering;

/// <summary>列表和详情共用同一配置点；包装器自身不参与保存。</summary>
public sealed class MeteringPointViewModel : LocalizedBindableBase, IDisposable
{
   public MeteringPointViewModel(MeteringGroupViewModel group, ConditionBaseItem model)
   {
      Group = group;
      Model = model;
      Model.PropertyChanged += OnModelChanged;
   }

   public MeteringGroupViewModel Group { get; }
   public ConditionBaseItem Model { get; private set; }
   public string? Name { get => Model.Name; set => Model.Name = value; }
   public int Index { get => Model.Index; set => Group.Move(this, value); }
   public bool CanMoveUp => Index > 0;
   public bool CanMoveDown => Index < Group.Count - 1;
   public AddFunItem? Mode
   {
      get => Group.Modes.FirstOrDefault(mode => mode.AddMode == Model.AddFunItem?.AddMode);
      set { if (value is not null) Group.ChangeMode(this, value); }
   }

   [LocalizedProperty] public string ConditionText => LangService.Instance.TranslateDisplay(Model.AddFunItem?.Description ?? "—");
   [LocalizedProperty] public string AlgorithmText => Group.AlgorithmText;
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
      SingleConditionWithIth single => Value(single.Value, single.IthEnable),
      CustomConditionItem single => Value(single.Value),
      _ => "—"
   };

   private static string Value(double? number, bool ith = false)
   {
      var text = number?.ToString("G", CultureInfo.CurrentCulture) ?? "—";
      return ith ? "Ith" + (number >= 0 ? "+" : "") + text : text;
   }

   internal void ReplaceModel(ConditionBaseItem replacement)
   {
      Model.PropertyChanged -= OnModelChanged;
      Model = replacement;
      Model.PropertyChanged += OnModelChanged;
      RaisePropertyChanged(nameof(Model));
      RaisePropertyChanged(nameof(Name));
      RaisePropertyChanged(nameof(Mode));
      RaisePropertyChanged(nameof(ConditionText));
      RaisePropertyChanged(nameof(ValueText));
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

   private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName == nameof(ConditionBaseItem.Name))
         RaisePropertyChanged(nameof(Name));
      else if (e.PropertyName == nameof(ConditionBaseItem.Index))
         RefreshOrder();
      else
      {
         RaisePropertyChanged(nameof(ValueText));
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
