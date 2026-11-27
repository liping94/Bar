using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Language;

namespace BarChip.View.Uc.UcMetering.ViewModels;

/// <summary>单值计量条件。电流点可使用 Ith 偏移，支持功率的类别额外提供单值功率点。</summary>
public class SinglePointMeteringViewModel : CalcBaseViewModel
{
   private readonly bool _supportsPower;

   public SinglePointMeteringViewModel(ConditionItem? condition, bool supportsPower = false) : base(condition)
   {
      _supportsPower = supportsPower;
      var language = LangService.Instance;
      var modes = new List<AddFunItem>
      {
         new() { Description = language.GetValue("UiAtCurrentMA"), AddMode = FuncAddMode.SpecifiedCur }
      };
      if (supportsPower)
         modes.Add(new() { Description = language.GetValue("UiAtPowerMW"), AddMode = FuncAddMode.SpecifiedPower });

      InitializeOptions(null, modes);
   }

   public override ConditionBaseItem GenerateItem(AddFunItem item) =>
      _supportsPower && item.AddMode == FuncAddMode.SpecifiedPower
         ? new CustomConditionItem { AddFunItem = item }
         : new SingleConditionWithIth { AddFunItem = item };
}
