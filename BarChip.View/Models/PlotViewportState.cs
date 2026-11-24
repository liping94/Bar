namespace BarChip.View.Models;

/// <summary>显示层保存的手动轴范围，不包含绘图控件；自动缩放时保持空集合。</summary>
public sealed class PlotViewportState
{
   public Dictionary<string, (double Min, double Max)> Ranges { get; } = new();
}
