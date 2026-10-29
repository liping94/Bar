using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Enums;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class SpectralMeteringViewModel : CalcBaseViewModel
{
   /// <summary>
   /// 初始化 SpectralMeteringViewModel 实例。
   /// </summary>
   /// <param name="item">当前条目。</param>
   public SpectralMeteringViewModel(ConditionItem? item = null) : base(item ?? new SpectralCondition())
   {
      // 旧配置按数字保存类型，枚举顺序变化可能将光谱读成 Vf；新增点位以光谱卡片类型为准。
      Condition.Type = DataType.Osa;
      InitializeOptions([], [
         new AddFunItem{Description = BarChip.Language.LangService.Instance.GetValue("UiAtCurrentMA"),AddMode = FuncAddMode.SpecifiedCur},
         new AddFunItem{Description = BarChip.Language.LangService.Instance.GetValue("UiAtPowerMW"),AddMode = FuncAddMode.SpecifiedPower}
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
            AddFunItem = item,ShowIndex = true
         },
         _ => new CustomConditionItem { AddFunItem = item,ShowIndex = true}
      };
     
   }
}
