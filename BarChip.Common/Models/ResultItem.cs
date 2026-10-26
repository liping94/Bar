using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BarChip.Data.Abstractions;

namespace BarChip.Common.Models;

/// <summary>
/// 测试结果项
/// </summary>
[Table("ResultItems")]
public class ResultItem
{
   /// <summary>同一次测试快照保持同一身份；创建新的 ResultItem 代表新的结果。</summary>
   [Key]
   public Guid Id { get; set; } = Guid.NewGuid();

   [Grade("阈值电流 / mA")]
   public double? Ith { get; set; }
   [Grade("工作电流 / mA")]
   public double? Iop { get; set; }
   [Grade("工作电压 / V")]
   public double? Vop { get; set; }
   [Grade("输出功率 / mW")]
   public double? Pout { get; set; }
   [Grade("峰值波长 / nm")]
   public double? PeakWavelength { get; set; }
   [Grade("斜率效率 / W/A")]
   public double? SlopeEfficiency { get; set; }
   [Grade("光谱宽度 / nm")]
   public double? SpectralWidth { get; set; }
   [Grade("串联电阻 / Ω")]
   public double? SeriesResistance { get; set; }
   [Grade("光谱点")]
   [JsonColumn]
   public OsaPoint[] OsaPoints { get; set; } = [];

   /// <summary>当前数值与点位结果的独立副本，防止下一颗测试改写历史记录。</summary>
   public ResultItem Snapshot()
   {
      var copy = (ResultItem)MemberwiseClone();
      copy.OsaPoints = OsaPoints?.Select(point => point?.Snapshot()!).ToArray() ?? [];
      return copy;
   }
}

public sealed class OsaPoint : IGradePoint
{
   public Guid PointId { get; set; }
   [Grade("中心波长 / nm")]
   public double? CenterWavelength { get; set; }
   [Grade("峰值功率 / dBm")]
   public double? PeakPower { get; set; }
   [Grade(("边模抑制比"))]
   public double? SmSr { get; set; }
   public OsaPoint Snapshot() => (OsaPoint)MemberwiseClone();
}

