using ScottPlot;

namespace BarChip.View.Models;

/// <summary>设计预览和运行图共用叠加配色，自动颜色随点位顺序分配。</summary>
internal static class PlotOverlapColors
{
    private static readonly IPalette Palette = new ScottPlot.Palettes.Category10();

    internal static Color Resolve(int pointPosition, string? colorOverride = null) =>
        colorOverride is null ? Palette.GetColor(pointPosition) : Color.FromHex(colorOverride);
}
