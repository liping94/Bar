namespace BarChip.Common.Models.Conditions;

/// <summary>单个计量点的结果补偿。系数无量纲，偏移量与结果使用同一单位。</summary>
public sealed record LinearCompensation
{
   internal static LinearCompensation Identity { get; } = new();

   public double Gain { get; init; } = 1d;
   public double Offset { get; init; }

   /// <summary>从原始结果计算 k × x + b。缺测时返回 null。</summary>
   public double? Apply(double? rawValue)
   {
      if (rawValue is not { } value)
         return null;

      var result = this == Identity ? value : Gain * value + Offset;
      return double.IsFinite(result) ? result
         : throw new ArgumentException("计量点补偿结果必须是有限数值。", nameof(rawValue));
   }
}
