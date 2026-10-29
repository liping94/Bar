using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

/// <summary>
/// 指定电流 指定功率
/// </summary>
public class VoltageMeteringViewModel : CalcBaseViewModel
{
   public VoltageMeteringViewModel(ConditionItem? item = null) : base(item)
   {
      InitializeOptions([],
      [
         new AddFunItem{Description = BarChip.Language.LangService.Instance.GetValue("UiAtCurrentMA"),AddMode = FuncAddMode.SpecifiedCur},
         new AddFunItem{Description = BarChip.Language.LangService.Instance.GetValue("UiAtPowerMW"),AddMode = FuncAddMode.SpecifiedPower}
        
      ]);
   }
   public override ConditionBaseItem GenerateItem(AddFunItem item)
   {
      return item.AddMode switch
      {
          FuncAddMode.SpecifiedPower => new CustomConditionItem{AddFunItem = item},
         _=> new SingleConditionWithIth{AddFunItem = item}
      };
   }
}