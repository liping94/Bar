namespace BarChip.Common.Models;

/// <summary>
/// 一根实物 Bar 的基础信息；用于内存组织，测试记录保存这些信息的独立快照。
/// </summary>
public class BarInfo
{
   /// <summary>Bar 的稳定身份，重新加载或重测时沿用原值。</summary>
   public Guid Id { get; set; } = Guid.NewGuid();

   /// <summary>现场使用的 Bar 编号。</summary>
   public string BarNo { get; set; } = "";

   /// <summary>在上料盒中的行列号，从左上角按 1 起算；未装料时为空。</summary>
   public (int Row, int Column)? MagazinePosition { get; set; }

   /// <summary>所属晶圆编号。</summary>
   public string? WaferNo { get; set; }

   /// <summary>产品编号。</summary>
   public string? ProductNo { get; set; }

   /// <summary>生产批次，不等同于测试轮次。</summary>
   public string? LotNo { get; set; }

   /// <summary>Bar 上的芯片；加入集合时由调用方设置对应的 BarId。</summary>
   public List<ChipInfo> Chips { get; } = [];
}
