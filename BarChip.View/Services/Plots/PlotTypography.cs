using System.Windows;
using System.Windows.Media;
using ScottPlot;
using ScottPlot.AxisPanels;
using SkiaSharp;

namespace BarChip.View.Services.Plots;

/// <summary>让 ScottPlot 与 WPF 控件使用同一界面字体，包括离屏导出。</summary>
internal static class PlotTypography
{
    private const string EmbeddedFontName = "BarChip.UiFont";
    private static readonly Lazy<string> Font = new(ResolveFont);

    internal static string FontName => Font.Value;

    internal static void Apply(Plot plot)
    {
        plot.Legend.FontName = FontName;
        plot.Axes.Title.Label.FontName = FontName;
        foreach (var axis in plot.Axes.GetAxes().OfType<AxisBase>())
        {
            axis.LabelFontName = FontName;
            axis.TickLabelStyle.FontName = FontName;
        }
    }

    private static string ResolveFont()
    {
        var family = Application.Current?.TryFindResource("UiFontFamily") as FontFamily ?? SystemFonts.MessageFontFamily;
        var regular = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        if (!regular.TryGetGlyphTypeface(out var regularGlyph) || regularGlyph.FontUri.Scheme != "pack")
            return family.Source;

        var emphasis = new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var emphasisUri = emphasis.TryGetGlyphTypeface(out var emphasisGlyph) ? emphasisGlyph.FontUri : regularGlyph.FontUri;
        // Skia 无法按系统字体名读取 WPF 程序集资源，由解析器提供内嵌字体原始数据。
        ScottPlot.Fonts.FontResolvers.Insert(0, new EmbeddedFontResolver(regularGlyph.FontUri, emphasisUri));
        return EmbeddedFontName;
    }

    private sealed class EmbeddedFontResolver(Uri regularUri, Uri emphasisUri) : IFontResolver
    {
        public SKTypeface? CreateTypeface(string name, bool bold, bool italic)
        {
            if (name != EmbeddedFontName)
                return null;

            using var stream = Application.GetResourceStream(bold ? emphasisUri : regularUri).Stream;
            using var data = SKData.Create(stream);
            return SKTypeface.FromData(data);
        }
    }
}
