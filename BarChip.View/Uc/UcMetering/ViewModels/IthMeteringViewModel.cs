using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public partial class IthMeteringViewModel : CalcBaseViewModel
{
   /// <summary>
   /// 初始化 IthMeteringViewModel 实例。
   /// </summary>
   /// <param name="item">当前条目。</param>
   public IthMeteringViewModel(ConditionItem? item = null): base(item)
   {
      InitializeOptions(
      [
         new FuncItem{Description = Language.LangService.Instance.GetValue("UiLinearFit"),FuncMode = FuncMode.LinearFit},
         new FuncItem{Description = Language.LangService.Instance.GetValue("UiHigherOrderDifferentiation"),FuncMode = FuncMode.SecondOrderDifferential}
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
   public override ConditionBaseItem GenerateItem(AddFunItem item) => new SimpleConditionItem
      { AddFunItem = item };
}
