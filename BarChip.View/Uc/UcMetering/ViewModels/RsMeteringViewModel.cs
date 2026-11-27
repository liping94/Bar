using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class RsMeteringViewModel : CalcBaseViewModel
{
   /// <summary>
   /// 两点拟合 线性拟合 指定电流区间(mA) 指定功率区间(mW)
   /// </summary>
   /// <param name="item">当前条目。</param>
   public RsMeteringViewModel(ConditionItem? item = null) : base(item)
   {
      InitializeOptions(
      [
         new FuncItem{Description = Language.LangService.Instance.GetValue("UiTwoPointFit"),FuncMode = FuncMode.SecondOrderDifferential},
         new FuncItem{Description = Language.LangService.Instance.GetValue("UiLinearFit"),FuncMode = FuncMode.LinearFit}
      ],
      [
         new AddFunItem{Description = Language.LangService.Instance.GetValue("UiCurrentRangeMA"),AddMode = FuncAddMode.SpecifiedCurRange},
         new AddFunItem{Description = Language.LangService.Instance.GetValue("UiPowerRangeMW"),AddMode = FuncAddMode.SpecifiedPowerRange}
      ]);
   }

   /// <summary>
   /// 根据当前算法选项创建计量参数项。
   /// </summary>
   /// <param name="item">当前条目。</param>
   /// <returns>根据当前算法创建的计量参数项。</returns>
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
