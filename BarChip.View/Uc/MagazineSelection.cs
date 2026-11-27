using BarChip.View.Enums;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Uc;

/// <summary>
/// 料盒槽位选择操作及其范围。
/// </summary>
/// <param name="Bars">Bar 记录集合。</param>
/// <param name="Mode">执行或显示模式。</param>
public sealed record MagazineSelection(IReadOnlyList<OperationBarViewModel> Bars, MagazineSelectionMode Mode)
{
   /// <summary>保留实际点击的槽位，Shift 扩展范围后芯片条仍查看点击的 Bar。</summary>
   public OperationBarViewModel? FocusBar { get; init; }
}
