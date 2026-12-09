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
   [DataField("passed", "工位判定", CsvHeader = "Pass")]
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

   /// <summary>当前 Chip 在各个 LIV 流程节点的测量结果，PointId 对应节点 ID。</summary>
   [ResultCollection(LivScanResult.SourceId, "LIV")]
   [NotMapped, JsonIgnore]
   public List<LivScanResult> LivResults { get; set; } = [];

   /// <summary>本次测量的分档结果。</summary>
   [DataField("Rank", "分档结果", CsvHeader = "Rank")]
   [TextColumn]
   public string? Rank { get; set; }

   /// <summary>本次测量的结构化分档明细，供生产良率按档位聚合统计。</summary>
   [JsonColumn]
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public List<ResultGradeEntry> GradeDetails { get; set; } = [];

   /// <summary>本次测量的不合格代码。</summary>
   [DataField("NgCode", "不合格代码", CsvHeader = "NgCode")]
   public string? NgCode { get; set; }

   /// <summary>关联文件的时间，保留现有字段；实际测量时间使用 TestTime。</summary>
   [DataField("FileTime", "文件时间", CsvHeader = "FileTime")]
   public DateTime? FileTime { get; set; }

   /// <summary>
   /// 光谱点。
   /// </summary>
   [ResultCollection(OsaPoint.SourceId, "光谱点")]
   [NotMapped, JsonIgnore]
   public List<OsaPoint> OsaPoints { get; set; } = [];

   /// <summary>当前 Chip 按工位的启用规则计算出的波长差，单位为 nm。</summary>
   [ResultCollection(Conditions.WavelengthDifferenceRule.SourceId, "波长差规则")]
   [NotMapped, JsonIgnore]
   public List<WavelengthDifferenceResult> WavelengthDifferences { get; set; } = [];

   /// <summary>按测试当时的规则名称读取差值。名称缺失或两端未测齐时返回 null。</summary>
   public double? GetWavelengthDifference(string? ruleName)
   {
      var name = ruleName?.Trim();
      return string.IsNullOrEmpty(name) ? null
         : WavelengthDifferences.FirstOrDefault(result =>
            string.Equals(result.RuleName, name, StringComparison.OrdinalIgnoreCase))?.Delta;
   }

   /// <summary>
   /// 当前芯片在各个 Vf 配置点上的电压结果。
   /// </summary>
   [ResultCollection(VfPoint.SourceId, "Vf电压")]
   [NotMapped, JsonIgnore]
   public List<VfPoint> VfPoints { get; set; } = [];

   /// <summary>本次测试的逐项合格判定。判定对象不可变，随测量载荷保存。</summary>
   [NotMapped, JsonIgnore, SnapshotIgnore]
   public QualificationEvaluationResult? Qualification { get; set; }

   /// <summary>按稳定 ID 保存结果集合和合格判定，无需为每种结果扩展数据库列。</summary>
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
   public ResultItem Snapshot()
   {
      var snapshot = DataSnapshot.Copy(this);
      snapshot.Qualification = Qualification;
      return snapshot;
   }
}

/// <summary>一次 LIV 扫描计算出的指标。</summary>
public sealed class LivScanResult : ResultPointBase
{
   public const string SourceId = "liv";
   public const string IthMetricId = "ith";

   /// <summary>
   /// 阈值电流
   /// </summary>
   [DataField(IthMetricId, "Ith", Unit = "mA")]
   public double? Ith { get; set; }
   /// <summary>
   /// 阈值功率
   /// </summary>
   [DataField("ith-po", "IthPo", Unit = "mW")]
   public double? IthPo { get; set; }
}

/// <summary>一条规则对当前 Chip 的计算结果。</summary>
public sealed class WavelengthDifferenceResult : ResultPointBase
{
   public string RuleName { get; set; } = "";

   [DataField("delta-wavelength", "波长差", Unit = "nm", CsvHeader = "DeltaWavelength")]
   public double? Delta { get; set; }
}

public sealed class OsaPoint : ResultPointBase
{
   public const string SourceId = "osa";

   /// <summary>
   /// 中心波长 / nm。
   /// </summary>
   [DataField("wavelength", "中心波长", Unit = "nm", CsvHeader = "WL")]
   public double? CenterWavelength { get; set; }
   /// <summary>
   /// 峰值功率 / dBm。
   /// </summary>
   [DataField("peak-power", "峰值功率", Unit = "dBm", CsvHeader = "PeakPower")]
   public double? PeakPower { get; set; }
   /// <summary>
   /// 边模抑制比。
   /// </summary>
   [DataField("smsr", "边模抑制比", Unit = "dB", CsvHeader = "SmSr")]
   public double? SmSr { get; set; }
}

/// <summary>单条分档规则在测试结果中的结构化记录，供统计聚合使用。</summary>
public sealed class ResultGradeEntry
{
   /// <summary>规则在配置中的序号。</summary>
   public int RuleNumber { get; set; }

   /// <summary>分档规则对应属性的显示名称。</summary>
   public string DisplayName { get; set; } = "";

   /// <summary>该条分档规则的匹配状态。</summary>
   public GradeMatchStatus Status { get; set; }

   /// <summary>唯一命中档位的编号；未命中或冲突时为空。</summary>
   public int? GradeNumber { get; set; }

   /// <summary>唯一命中档位的名称；未命中或冲突时为空。</summary>
   public string? GradeName { get; set; }

   /// <summary>唯一命中档位的显示颜色；未命中或冲突时为空。</summary>
   public string? GradeColor { get; set; }
}
