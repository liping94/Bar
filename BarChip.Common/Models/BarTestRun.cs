using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BarChip.Data.Abstractions;

namespace BarChip.Common.Models;

/// <summary>Bar 测试轮次的生命周期状态。数值写入生产数据库，发布后保持固定。</summary>
public enum BarTestRunState
{
   /// <summary>轮次已开始，尚未结束。</summary>
   Running = 0,
   /// <summary>计划内的芯片和工位均已提交结果。</summary>
   Completed = 1,
   /// <summary>轮次停止、提前结束或因进程退出而中断。</summary>
   Interrupted = 2,
   /// <summary>本轮执行发生故障。</summary>
   Failed = 3
}

/// <summary>
/// 一根 Bar 的一轮测试计划与执行状态；开始测试前保存计划，重测时创建新的实例。
/// </summary>
[Table("BarTestRuns")]
public class BarTestRun
{
   /// <summary>本轮测试的唯一标识，关联到 ResultItem.TestRunId。</summary>
   [Key]
   public Guid Id { get; set; } = Guid.NewGuid();

   /// <summary>实物 Bar 的稳定身份。</summary>
   [DatabaseIndex]
   public Guid BarId { get; set; }

   /// <summary>本轮开始时的 Bar 编号。</summary>
   [MaxLength(128)]
   public string? BarNo { get; set; }

   /// <summary>本轮所重测的原轮次；首次测试为空。</summary>
   public Guid? RetestOfRunId { get; set; }

   /// <summary>重测原因。</summary>
   public string? RetestReason { get; set; }

   /// <summary>测试配置版本；调用方应保证可由该版本找回对应配置。</summary>
   [MaxLength(128)]
   public string? ConfigurationVersion { get; set; }

   /// <summary>本轮使用的汇总判定规则版本。</summary>
   [MaxLength(128)]
   public string? RuleVersion { get; set; }

   /// <summary>启动本轮测试的操作人员，各工位结果另存实际操作人员。</summary>
   [MaxLength(128)]
   public string? Operator { get; set; }

   /// <summary>本轮实际开始时间。</summary>
   [DatabaseIndex]
   public DateTimeOffset? StartedAt { get; set; }

   /// <summary>本轮结束或中断的时间。</summary>
   public DateTimeOffset? EndedAt { get; set; }

   /// <summary>本轮执行状态。</summary>
   public BarTestRunState State { get; set; } = BarTestRunState.Running;
   /// <summary>任务启动时选定的记录类别，true 表示模拟。</summary>
   public bool Simulation { get; set; }
   /// <summary>记录启动时的运行模式，单工位依次运行仍属于整线轮次。</summary>
   public bool? Independent { get; set; }
   /// <summary>与 ConfigurationVersion 哈希对应的完整冻结配置。</summary>
   [TextColumn] public string ConfigurationJson { get; set; } = "";
   public int SlotNumber { get; set; }

   /// <summary>本轮必测芯片的身份与位置快照，不随界面列表变化。</summary>
   [JsonColumn]
   public List<TestRunChip> ExpectedChips { get; set; } = [];

   /// <summary>本轮必测工位及测试项快照，当前计划表示每颗芯片需要完成全部这些工位。</summary>
   [JsonColumn]
   public List<TestRunStation> ExpectedStations { get; set; } = [];

   /// <summary>复制本轮计划及状态，隔离后续对列表或计划项的修改。</summary>
   /// <returns>保留本轮身份的独立快照。</returns>
   public BarTestRun Snapshot()
   {
      var copy = (BarTestRun)MemberwiseClone();
      copy.ExpectedChips = ExpectedChips.Select(chip => chip.Snapshot()).ToList();
      copy.ExpectedStations = ExpectedStations.Select(station => station.Snapshot()).ToList();
      return copy;
   }
}

/// <summary>测试开始时固定的芯片身份和位置。</summary>
public class TestRunChip
{
   /// <summary>所属 Bar 内的芯片标识。</summary>
   public string ChipId { get; set; } = "";

   /// <summary>芯片位置，从 1 开始。</summary>
   public int ChipNumber { get; set; }

   /// <summary>复制当前计划项。</summary>
   /// <returns>独立的芯片计划项。</returns>
   public TestRunChip Snapshot() => (TestRunChip)MemberwiseClone();
}

/// <summary>测试开始时固定的工位和必测项。</summary>
public class TestRunStation
{
   /// <summary>工位的稳定身份。</summary>
   public Guid StationId { get; set; }

   /// <summary>本轮开始时的工位名称。</summary>
   public string StationName { get; set; } = "";

   /// <summary>业务定义的必测项键；完成性检查应按键核对，不能仅统计结果行数。</summary>
   public List<string> RequiredTestItems { get; set; } = [];

   /// <summary>复制当前工位及必测项。</summary>
   /// <returns>独立的工位计划项。</returns>
   public TestRunStation Snapshot()
   {
      var copy = (TestRunStation)MemberwiseClone();
      copy.RequiredTestItems = RequiredTestItems.ToList();
      return copy;
   }
}
