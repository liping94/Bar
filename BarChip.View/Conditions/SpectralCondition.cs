using BarChip.View.Enums;

namespace BarChip.View.Conditions;
/// <summary>
/// 光谱测试条件  
/// </summary>
public class SpectralCondition: ConditionItem
{
   public SpectralCondition(string? title = "光谱测")
   {
      Title = title;
      Type = DataType.Osa;
   }
}
