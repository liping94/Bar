using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class SpectralMeteringViewModel : CalcBaseViewModel
{
   /// <summary>
   /// 初始化 SpectralMeteringViewModel 实例。
   /// </summary>
   /// <param name="item">当前条目。</param>
   public SpectralMeteringViewModel(ConditionItem? item = null) : base(item)
   {
      InitializeOptions([], [
         new AddFunItem{Description = "指定电流(mA)",AddMode = FuncAddMode.SpecifiedCur},
         new AddFunItem{Description = "指定功率(mW)",AddMode = FuncAddMode.SpecifiedPower}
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
         FuncAddMode.SpecifiedCur => new SingleConditionWithIth
         {
            AddFunItem = item
         },
         _ => new CustomConditionItem { AddFunItem = item }
      };
   }
}