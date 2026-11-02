using BarChip.View.Enums;

namespace BarChip.View.Conditions;

public sealed class VoltageCondition : ConditionItem
{
   /// <summary>
   /// 初始化 Vf 条件的标题和业务类型。
   /// </summary>
   public VoltageCondition()
   {
      Title = Language.LangService.Instance
         .GetValue("UiVfVoltageCalculation");

      Type = DataType.Vf;
   }
}