using System.Collections.ObjectModel;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Uc.UcMetering.Enums;
using BarChip.View.Uc.UcMetering.Models;

namespace BarChip.View.Uc.UcMetering.ViewModels;

/// <summary>
/// 指定电流  指定电压  指定功率
/// </summary>
public class IoMeteringViewModel : CalcBaseViewModel
{
   public IoMeteringViewModel()
   {
      InitializeOptions([],
      [
         new AddFunItem{Description = "指定电流(mA)",AddMode = FuncAddMode.SpecifiedCur},
         new AddFunItem{Description = "指定功率(mW)",AddMode = FuncAddMode.SpecifiedPower},
         new AddFunItem{Description = "指定电压(V)",AddMode = FuncAddMode.SpecifiedVoltage}
      ]);
   }

   public override ConditionBaseItem GenerateItem(AddFunItem item)
   {
      return item.AddMode switch
      {
         FuncAddMode.SpecifiedPower => new SimpleConditionItem
         {
            AddFunItem = item
         },
         FuncAddMode.SpecifiedVoltage => new SimpleConditionItem
         {
            AddFunItem = item
         },
         _ => new SingleConditionWithIth
         {
            AddFunItem = item
         }
      };
   }
}
