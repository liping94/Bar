using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BarChip.Data.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.Common.Models;

/// <summary>
/// 一颗 Chip 在一个工位的一次测量记录，包含测试当时的身份、产品信息和测量值。
/// </summary>
[Table("TestResult")]
public class ResultItem
{
   /// <summary>
   /// 同一次测试快照保持同一身份；创建新的 ResultItem 代表新的结果。
   /// </summary>
   [Key]
   public Guid Id { get; set; } = Guid.NewGuid();

   /// <summary>所属测试轮次，由调用方传入，整根 Bar 重测时使用新的轮次。</summary>
   [DatabaseIndex]
   public Guid TestRunId { get; set; }

   [DatabaseIndex]
   public Guid StationId { get; set; }
   public string StationName { get; set; } = "";
   public bool? Passed { get; set; }

   /// <summary>实物 Bar 的稳定身份。</summary>
   [DatabaseIndex]
   public Guid BarId { get; set; }

   /// <summary>测试当时的 Bar 编号。</summary>
   [MaxLength(128)]
   public string? BarNo { get; set; }

   /// <summary>所属 Bar 内的芯片标识，重测时保持不变。</summary>
   [MaxLength(128)]
   public string? ChipId { get; set; }

   /// <summary>芯片在 Bar 上的位置，从 1 开始。</summary>
   public int ChipNumber { get; set; }


   /// <summary>实际测量时间；由测量完成处填写，保存重试时沿用原时间。</summary>
   public DateTimeOffset? TestTime { get; set; }

   /// <summary>测试当时的操作人员。</summary>
   [MaxLength(128)]
   public string? Operator { get; set; }

   /// <summary>测试当时的晶圆编号。</summary>
   [MaxLength(128)]
   public string? WaferNo { get; set; }

   /// <summary>测试当时的产品编号。</summary>
   [MaxLength(128)]
   public string? ProductNo { get; set; }

   /// <summary>测试当时的生产批次，不等同于 TestRunId。</summary>
   [MaxLength(128)]
   public string? LotNo { get; set; }

   /// <summary>
   /// 阈值电流 / mA。
   /// </summary>
   [Grade("阈值电流", Id = "ith", Unit = "mA")]
   [ExportName("Ith", Id = "ith", DisplayName = "阈值电流", Unit = "mA")]
   public double? Ith { get; set; }

   /// <summary>本次测量的分档结果。</summary>
   [ExportName("Rank", DisplayName = "分档结果")]
   public string? Rank { get; set; }

   /// <summary>本次测量的不合格代码。</summary>
   [ExportName("NgCode", DisplayName = "不合格代码")]
   public string? NgCode { get; set; }

   /// <summary>关联文件的时间，保留现有字段；实际测量时间使用 TestTime。</summary>
   [ExportName("FileTime", DisplayName = "文件时间")]
   public DateTime? FileTime { get; set; }



   /// <summary>
   /// 光谱点。
   /// </summary>
   [Grade("光谱点", Id = "osa")]
   [NotMapped, JsonIgnore]
   public List<OsaPoint> OsaPoints { get; set; } = [];

   /// <summary>
   /// 当前芯片在各个 Vf 配置点上的电压结果。
   /// </summary>
   [Grade("Vf电压", Id = "vf")]
   [NotMapped, JsonIgnore]
   public List<VfPoint> VfPoints { get; set; } = [];

   /// <summary>所有带 Grade 的结果集合按稳定 ID 存入同一列，新增集合无需新增数据库列。</summary>
   [JsonColumn, SnapshotIgnore]
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public Dictionary<string, JArray> MeasurementData
   {
      get => MeasurementPayload.Capture(this);
      set => MeasurementPayload.Restore(this, value);
   }

   /// <summary>
   /// 当前数值与点位结果的独立副本，防止下一颗测试改写历史记录。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public ResultItem Snapshot() => DataSnapshot.Copy(this);
}

public sealed class OsaPoint : ResultPointBase
{
   /// <summary>
   /// 中心波长 / nm。
   /// </summary>
   [Grade("中心波长", Id = "wavelength", Unit = "nm")]
   [ExportName("WL", Id = "wavelength", DisplayName = "中心波长", Unit = "nm")]
   public double? CenterWavelength { get; set; }
   /// <summary>
   /// 峰值功率 / dBm。
   /// </summary>
   [Grade("峰值功率", Id = "peak-power", Unit = "dBm")]
   [ExportName("PeakPower", Id = "peak-power", DisplayName = "峰值功率", Unit = "dBm")]
   public double? PeakPower { get; set; }
   /// <summary>
   /// 边模抑制比。
   /// </summary>
   [Grade("边模抑制比", Id = "smsr", Unit = "dB")]
   [ExportName("SmSr", Id = "smsr", DisplayName = "边模抑制比")]
   public double? SmSr { get; set; }
}
