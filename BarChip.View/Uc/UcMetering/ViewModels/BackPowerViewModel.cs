using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class BackPowerViewModel : CalcBaseViewModel
{

   public BackPowerViewModel(ConditionItem? item) : base(item)
   {
      InitializeOptions(
         [
         ],
         [
            new AddFunItem{Description = BarChip.Language.LangService.Instance.GetValue("UiAtCurrentMA"),AddMode = FuncAddMode.SpecifiedCur},
         ]);
   }

   public override ConditionBaseItem GenerateItem(AddFunItem item) => new SingleConditionWithIth { AddFunItem = item };

}