using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BarChip.Data.Abstractions;

namespace BarChip.Common.Models;

/// <summary>一颗芯片在一轮测试中的全工位结论，保留实际采用的原始结果身份。</summary>
[Table("ChipTestSummaries")]
public class ChipTestSummary
{
   /// <summary>本次汇总记录的唯一标识，重新判定时创建新记录以保留历史。</summary>
   [Key]
   public Guid Id { get; set; } = Guid.NewGuid();

   /// <summary>所属测试轮次。</summary>
   [DatabaseIndex]
   public Guid TestRunId { get; set; }

   /// <summary>所属实物 Bar 的稳定身份。</summary>
   [DatabaseIndex]
   public Guid BarId { get; set; }

   /// <summary>汇总时的 Bar 编号。</summary>
   [MaxLength(128)]
   public string? BarNo { get; set; }

   /// <summary>所属 Bar 内的芯片标识。</summary>
   [MaxLength(128)]
   public string? ChipId { get; set; }

   /// <summary>芯片在 Bar 上的位置。</summary>
   public int ChipNumber { get; set; }


   /// <summary>最终分档。</summary>
   public string? Rank { get; set; }

   /// <summary>最终不合格代码。</summary>
   public string? NgCode { get; set; }

   /// <summary>此次汇总采用的规则版本。</summary>
   [MaxLength(128)]
   public string? RuleVersion { get; set; }

   /// <summary>实际执行汇总的时间，保存重试时沿用原时间。</summary>
   public DateTimeOffset? SummarizedAt { get; set; }

   /// <summary>此次判定实际采用的 ResultItem.Id，便于追溯工位重测时的选择。</summary>
   [JsonColumn]
   public List<Guid> ResultIds { get; set; } = [];

   /// <summary>复制汇总结果及其来源列表。</summary>
   /// <returns>保留本次汇总身份的独立快照。</returns>
   public ChipTestSummary Snapshot()
   {
      var copy = (ChipTestSummary)MemberwiseClone();
      copy.ResultIds = ResultIds.ToList();
      return copy;
   }
}
