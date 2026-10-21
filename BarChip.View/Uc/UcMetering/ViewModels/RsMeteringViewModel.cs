using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class RsMeteringViewModel : CalcBaseViewModel
{
   public RsMeteringViewModel(ConditionItem? item = null) : base(item)
   {
      InitializeOptions(
      [
         new FuncItem{Description = "两点拟合",FuncMode = FuncMode.SecondOrderDifferential},
         new FuncItem{Description = "线性拟合",FuncMode = FuncMode.LinearFit}
      ],
      [
         new AddFunItem{Description = "指定电流区间(mA)",AddMode = FuncAddMode.SpecifiedCurRange},
         new AddFunItem{Description = "指定功率区间(mW)",AddMode = FuncAddMode.SpecifiedPowerRange}
      ]);
   }

   public override ConditionBaseItem GenerateItem(AddFunItem item)
   {
      return item.AddMode switch
      {
         FuncAddMode.SpecifiedPowerRange => new SimpleConditionItem
         {
            AddFunItem = item
         },
         _ => new ExtendConditionItem
         {
            AddFunItem = item
         }
      };
}
}
