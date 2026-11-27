using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;


public class IoMeteringViewModel : CalcBaseViewModel
{
   /// <summary>
   /// 指定电流  指定电压  指定功率 无算法
   /// </summary>
   /// <param name="item">当前条目。</param>
   public IoMeteringViewModel(ConditionItem? item = null):base(item)
   {
      InitializeOptions([],
      [
         new AddFunItem{Description = Language.LangService.Instance.GetValue("UiAtCurrentMA"),AddMode = FuncAddMode.SpecifiedCur},
         new AddFunItem{Description = Language.LangService.Instance.GetValue("UiAtPowerMW"),AddMode = FuncAddMode.SpecifiedPower},
         new AddFunItem{Description = Language.LangService.Instance.GetValue("UiAtVoltageV"),AddMode = FuncAddMode.SpecifiedVoltage}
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
