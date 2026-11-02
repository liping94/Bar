namespace BarChip.View.Models.Plots;

/// <summary>
/// 曲线编辑器的通用选项。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Name">名称。</param>
public sealed record PlotChoice<T>(T Value, string Name);
