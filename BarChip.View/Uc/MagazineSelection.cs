using BarChip.View.Enums;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Uc;

/// <summary>
/// 料盒槽位选择操作及其范围。
/// </summary>
/// <param name="Bars">Bar 记录集合。</param>
/// <param name="Mode">执行或显示模式。</param>
public sealed record MagazineSelection(IReadOnlyList<OperationBarViewModel> Bars, MagazineSelectionMode Mode);
