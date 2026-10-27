using BarChip.View.Enums;

namespace BarChip.View.Conditions;
/// <summary>
/// 光谱测试条件
/// </summary>
public class SpectralCondition: ConditionItem
{
   /// <summary>
   /// 规范化测量点标识集合。
   /// </summary>
   public void NormalizePointIds()
   {
      ConditionItems ??= new();
      var ids = new HashSet<Guid>();
      foreach (var point in ConditionItems)
      {
         if (point is null) throw new System.IO.InvalidDataException("光谱配置包含空点位。");
         if (point.PointId == Guid.Empty) point.PointId = Guid.NewGuid();
         if (!ids.Add(point.PointId)) throw new System.IO.InvalidDataException($"光谱配置点身份重复：{point.PointId}。");
      }
   }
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
