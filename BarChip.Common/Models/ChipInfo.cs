namespace BarChip.Common.Models;

/// <summary>
/// 一颗实物芯片的身份和当前运行状态；一颗芯片可以关联多份工位测试结果。
/// </summary>
public class ChipInfo
{
   /// <summary>所属 Bar 的稳定身份。</summary>
   public Guid BarId { get; set; }

   /// <summary>芯片标识，在所属 Bar 内唯一，重测时保持不变。</summary>
   public string ChipId { get; set; } = "";

   /// <summary>芯片在 Bar 上的位置，从 1 开始。</summary>
   public int ChipNumber { get; set; }

   /// <summary>当前需要展示的结果；数据库查询和集合更新由调用方负责。</summary>
   public List<ResultItem> Results { get; } = [];
}
