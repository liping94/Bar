using System.Collections.ObjectModel;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Uc.UcMetering.Enums;
using BarChip.View.Uc.UcMetering.Models;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class KinkMeteringViewModel : CalcBaseViewModel
{
   public KinkMeteringViewModel()
   {
      InitializeOptions(
      [
         new FuncItem{Description = "多阶拟合",FuncMode = FuncMode.MultiOrderDifferential}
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
