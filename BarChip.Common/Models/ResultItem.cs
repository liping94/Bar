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
   /// <summary>
   /// 同一次测试快照保持同一身份；创建新的 ResultItem 代表新的结果。
   /// </summary>
   [Key]
   public Guid Id { get; set; } = Guid.NewGuid();

   /// <summary>
   /// 阈值电流 / mA。
   /// </summary>
   [Grade("阈值电流 / mA")]
   [ExportName("Ith")]
   public double? Ith { get; set; }
   /// <summary>
   /// 工作电流 / mA。
   /// </summary>
   [Grade("工作电流 / mA")]
   [ExportName("Iop")]
   public double? Iop { get; set; }
   /// <summary>
   /// 工作电压 / V。
   /// </summary>
   [Grade("工作电压 / V")]
   [ExportName("Vop")]
   public double? Vop { get; set; }
   /// <summary>
   /// 输出功率 / mW。
   /// </summary>
   [Grade("输出功率 / mW")]
   [ExportName("Pout")]
   public double? Pout { get; set; }
   /// <summary>
   /// 峰值波长 / nm。
   /// </summary>
   [Grade("峰值波长 / nm")]
   [ExportName("PeakWL")]
   public double? PeakWavelength { get; set; }
   /// <summary>
   /// 斜率效率 / W/A。
   /// </summary>
   [Grade("斜率效率 / W/A")]
   [ExportName("SE")]
   public double? SlopeEfficiency { get; set; }
   /// <summary>
   /// 光谱宽度 / nm。
   /// </summary>
   [Grade("光谱宽度 / nm")]
   [ExportName("Width")]
   public double? SpectralWidth { get; set; }
   /// <summary>
   /// 串联电阻 / Ω。
   /// </summary>
   [Grade("串联电阻 / Ω")]
   [ExportName("Rs")]
   public double? SeriesResistance { get; set; }
   /// <summary>
   /// 光谱点。
   /// </summary>
   [Grade("光谱点")]
   [JsonColumn]
   public OsaPoint[] OsaPoints { get; set; } = [];

   /// <summary>
   /// 当前数值与点位结果的独立副本，防止下一颗测试改写历史记录。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public ResultItem Snapshot()
   {
      var copy = (ResultItem)MemberwiseClone();
      copy.OsaPoints = OsaPoints?.Select(point => point?.Snapshot()!).ToArray() ?? [];
      return copy;
   }
}

public sealed class OsaPoint : IGradePoint
{
   /// <summary>
   /// 测量点的稳定标识。
   /// </summary>
   public Guid PointId { get; set; }
   /// <summary>
   /// 中心波长 / nm。
   /// </summary>
   [Grade("中心波长 / nm")]
   [ExportName("WL")]
   public double? CenterWavelength { get; set; }
   /// <summary>
   /// 峰值功率 / dBm。
   /// </summary>
   [Grade("峰值功率 / dBm")]
   [ExportName("PeakPower")]
   public double? PeakPower { get; set; }
   /// <summary>
   /// 边模抑制比。
   /// </summary>
   [Grade(("边模抑制比"))]
   [ExportName("SmSr")]
   public double? SmSr { get; set; }
   /// <summary>
   /// 创建当前数据的快照。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public OsaPoint Snapshot() => (OsaPoint)MemberwiseClone();
}

