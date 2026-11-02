using BarChip.View.Uc.UcMatrix;

namespace BarChip.View.Models.Operation;

/// <summary>
/// 料盒排列方向的选项。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Name">名称。</param>
public sealed record MagazineDirectionItem(MatrixArrangeDirection Value, string Name);
