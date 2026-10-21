using System.Collections.ObjectModel;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Uc.UcMetering.Enums;
using BarChip.View.Uc.UcMetering.Models;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public partial class IthMeteringViewModel : CalcBaseViewModel
{
   public IthMeteringViewModel(ConditionItem? item = null): base(item)
   {
      InitializeOptions(
      [
         new FuncItem{Description = "线性拟合",FuncMode = FuncMode.LinearFit},
         new FuncItem{Description = "多阶微分",FuncMode = FuncMode.SecondOrderDifferential}
      ],
      [
         new AddFunItem{Description = "指定电流区间(mA)",AddMode = FuncAddMode.SpecifiedCurRange},
         new AddFunItem{Description = "指定功率区间(mW)",AddMode = FuncAddMode.SpecifiedPowerRange}
      ]);
   }

   public override ConditionBaseItem GenerateItem(AddFunItem item) => new SimpleConditionItem
      { AddFunItem = item };
}
