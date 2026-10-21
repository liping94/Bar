using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class SpectralMeteringViewModel : CalcBaseViewModel
{
   public SpectralMeteringViewModel(ConditionItem? item = null) : base(item)
   {
      InitializeOptions([], [
         new AddFunItem{Description = "指定电流(mA)",AddMode = FuncAddMode.SpecifiedCur},
         new AddFunItem{Description = "指定功率(mW)",AddMode = FuncAddMode.SpecifiedPower}
         ]);
   }
   public override ConditionBaseItem GenerateItem(AddFunItem item)
   {
      return item.AddMode switch
      {
         FuncAddMode.SpecifiedCur => new SingleConditionWithIth
         {
            AddFunItem = item
         },
         _ => new CustomConditionItem { AddFunItem = item }
      };
   }
}