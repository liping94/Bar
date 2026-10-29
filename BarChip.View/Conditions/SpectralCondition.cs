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
   public SpectralCondition(string? title = null)
   {
      Title = title ?? BarChip.Language.LangService.Instance.GetValue("UiSpectrumTest");
      Type = DataType.Osa;
   }
}
