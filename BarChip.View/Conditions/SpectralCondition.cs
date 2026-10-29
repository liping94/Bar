using BarChip.View.Enums;

namespace BarChip.View.Conditions;
/// <summary>
/// 光谱测试条件
/// </summary>
public class SpectralCondition: ConditionItem
{
   /// <summary>
   /// 初始化 SpectralCondition 实例。
   /// </summary>
   /// <param name="title">标题。</param>
   public SpectralCondition(string? title = "光谱测试")
   {
      Title = title;
      Type = DataType.Osa;
   }
}
