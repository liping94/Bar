using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

/// <summary>
/// 指定电流  指定电压  指定功率
/// </summary>
public class IoMeteringViewModel : CalcBaseViewModel
{
   /// <summary>
   /// 初始化 IoMeteringViewModel 实例。
   /// </summary>
   /// <param name="item">当前条目。</param>
   public IoMeteringViewModel(ConditionItem? item = null):base(item)
   {
      InitializeOptions([],
      [
         new AddFunItem{Description = "指定电流(mA)",AddMode = FuncAddMode.SpecifiedCur},
         new AddFunItem{Description = "指定功率(mW)",AddMode = FuncAddMode.SpecifiedPower},
         new AddFunItem{Description = "指定电压(V)",AddMode = FuncAddMode.SpecifiedVoltage}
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
