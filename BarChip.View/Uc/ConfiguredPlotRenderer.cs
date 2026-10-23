using System.Globalization;
using System.IO;
using BarChip.Flow;
using BarChip.View.Models;
using ScottPlot;
using ScottPlot.AxisPanels;
using ScottPlot.Grids;
using ScottPlot.TickGenerators;

namespace BarChip.View.Uc;

/// <summary>把纯参数快照映射为当前 Plot 专有的轴与曲线，不修改共享参数。</summary>
internal sealed class ConfiguredPlotRenderer
{
    private readonly List<IAxis> _additional = new();
    private Dictionary<string, IAxis> _axes = new();
    internal IReadOnlyDictionary<string, IAxis> Axes => _axes;
    internal string MissingSources { get; private set; } = "";
    private static readonly Lazy<string> Font = new(ResolveFont);
    private static string ResolveFont()
    {
        var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        var regular = Path.Combine(fonts, "msyh.ttc"); var bold = Path.Combine(fonts, "msyhbd.ttc");
        if (File.Exists(regular))
        {
            Fonts.AddFontFile("BarChipPlot", regular);
            Fonts.AddFontFile("BarChipPlot", File.Exists(bold) ? bold : regular, true);
            return "BarChipPlot";
        }
        return Fonts.Detect("曲线坐标光功率");
    }
    internal void Draw(Plot plot, PlotTypeDefinition configuration, IReadOnlyList<OperationCurveSeries> data, Color surface, Color foreground, bool resetRanges, bool showHeading, string usageKey)
    {
        var previous = _axes.ToDictionary(p => p.Key, p => (p.Value.Min, p.Value.Max));
        plot.Clear(); foreach (var axis in _additional) plot.Axes.Remove(axis); _additional.Clear(); _axes = new();
        plot.Axes.CustomGrids.Clear(); plot.Axes.DefaultGrid.IsVisible = false;
        var heading = showHeading && configuration.ShowTitle
            ? string.Join("\n", new[] { configuration.Title, configuration.Subtitle }.Where(t => !string.IsNullOrWhiteSpace(t))) : "";
        plot.Title(heading);
        // 无标题时只保留刻度文字所需的顶部留白，避免最上方的 Y 轴刻度被裁切。
        plot.Axes.Title.MinimumSize = heading.Length > 0 ? 14 : 8;
        plot.Axes.Title.Label.FontName = Font.Value;
        plot.Axes.Title.Label.FontSize = 12;
        plot.Axes.Title.Label.ForeColor = foreground;
        var standard = new Dictionary<PlotAxisPosition, IAxis> { { PlotAxisPosition.Bottom, plot.Axes.Bottom }, { PlotAxisPosition.Top, plot.Axes.Top }, { PlotAxisPosition.Left, plot.Axes.Left }, { PlotAxisPosition.Right, plot.Axes.Right } };
        foreach (var a in standard.Values) a.IsVisible = false;
        var used = new HashSet<PlotAxisPosition>();
        foreach (var definition in configuration.Axes)
        {
            IAxis a;
            if (used.Add(definition.Position)) a = standard[definition.Position];
            else { a = definition.Position switch { PlotAxisPosition.Bottom => plot.Axes.AddBottomAxis(), PlotAxisPosition.Top => plot.Axes.AddTopAxis(), PlotAxisPosition.Left => plot.Axes.AddLeftAxis(), _ => plot.Axes.AddRightAxis() }; _additional.Add(a); }
            _axes.Add(definition.Id, a); a.IsVisible = definition.Visible;
            var panel = (AxisBase)a; panel.LabelText = definition.Title; panel.LabelFontName = Font.Value; panel.LabelFontSize = 12; panel.LabelBold = false;
            a.TickLabelStyle.FontName = Font.Value; a.TickLabelStyle.FontSize = 10;
            panel.Color(Color.FromHex(definition.Color));
            a.TickGenerator = definition.AutomaticTicks ? new NumericAutomatic { LabelFormatter = v => definition.ShowLabels ? v.ToString(definition.TickFormat, CultureInfo.InvariantCulture) : "", MinorTickGenerator = new EvenlySpacedMinorTickGenerator(Math.Max(0, definition.MinorDivisions - 1)) } : new ConfiguredTicks(definition);
        }
        var sources = data.Where(s => s.X.Length > 0 && s.X.Length == s.Y.Length && s.X.All(double.IsFinite) && s.Y.All(double.IsFinite))
            .GroupBy(s => s.SourceKey ?? LegacyKey(s, usageKey.Length > 0 ? usageKey : configuration.ConfigId, data.Count)).ToDictionary(g => g.Key, g => g.First());
        var missing = configuration.Series.Where(s => s.Visible && !sources.ContainsKey(s.SourceKey)).Select(s => s.SourceKey).Distinct().ToArray();
        MissingSources = data.Count > 0 && missing.Length > 0 ? "缺少有效数据：" + string.Join("、", missing) : "";
        foreach (var s in configuration.Series.Where(s => s.Visible))
        {
            if (!sources.TryGetValue(s.SourceKey, out var source) || !_axes.TryGetValue(s.XAxisId, out var x) || !_axes.TryGetValue(s.YAxisId, out var y)) continue;
            var scatter = plot.Add.Scatter(source.X, source.Y); scatter.Axes.XAxis = (IXAxis)x; scatter.Axes.YAxis = (IYAxis)y;
            scatter.LegendText = s.Name; scatter.Color = Color.FromHex(s.Color).WithAlpha(s.Opacity); scatter.LineWidth = (float)s.Width;
            scatter.LinePattern = s.LineStyle switch { PlotLineStyle.Dash => LinePattern.Dashed, PlotLineStyle.Dot => LinePattern.Dotted, PlotLineStyle.DashDot => new LinePattern([6, 3, 1, 3], 0, "DashDot"), _ => LinePattern.Solid };
            scatter.MarkerSize = s.Marker == PlotMarker.None ? 0 : 5;
            scatter.MarkerShape = s.Marker switch { PlotMarker.Square => MarkerShape.FilledSquare, PlotMarker.Diamond => MarkerShape.FilledDiamond, _ => MarkerShape.FilledCircle };
        }
        foreach (var definition in configuration.Axes)
        {
            var axis = _axes[definition.Id];
            if (!resetRanges && previous.TryGetValue(definition.Id, out var range)) { axis.Range.Set(range.Min, range.Max); continue; }
            var min = definition.Minimum; var max = definition.Maximum;
            if (definition.AutoRange)
            {
                var values = configuration.Series.Where(s => s.Visible && (definition.Direction == PlotAxisDirection.X ? s.XAxisId : s.YAxisId) == definition.Id && sources.ContainsKey(s.SourceKey))
                    .Select(s=>s.SourceKey).Distinct().SelectMany(key => definition.Direction == PlotAxisDirection.X ? sources[key].X : sources[key].Y);
                var dataMin=double.PositiveInfinity;var dataMax=double.NegativeInfinity;
                foreach(var value in values){dataMin=Math.Min(dataMin,value);dataMax=Math.Max(dataMax,value);}
                if (double.IsFinite(dataMin)) { min = dataMin; max = dataMax; var padding = Math.Max((max - min) * .05, Math.Max(Math.Abs(min), 1) * 1e-6); min -= padding; max += padding; }
            }
            axis.Range.Set(min, max);
        }
        plot.FigureBackground.Color = surface; plot.DataBackground.Color = surface;
        foreach (var definition in configuration.Axes.Where(a => a.Grid && a.Visible && configuration.ShowGrid))
        {
            var x = definition.Direction == PlotAxisDirection.X ? (IXAxis)_axes[definition.Id] : _axes.Values.OfType<IXAxis>().FirstOrDefault();
            var y = definition.Direction == PlotAxisDirection.Y ? (IYAxis)_axes[definition.Id] : _axes.Values.OfType<IYAxis>().FirstOrDefault();
            if (x is null || y is null) continue;
            var grid = new DefaultGrid(x, y) { MajorLineColor = foreground.WithAlpha(.14), MinorLineColor = foreground.WithAlpha(configuration.ShowMinorGrid ? .06 : 0) };
            grid.XAxisStyle.IsVisible = definition.Direction == PlotAxisDirection.X; grid.YAxisStyle.IsVisible = definition.Direction == PlotAxisDirection.Y; plot.Axes.CustomGrids.Add(grid);
        }
        plot.Legend.FontName = Font.Value; plot.Legend.FontSize = 11; plot.Legend.FontColor = foreground; plot.Legend.BackgroundColor = surface.WithAlpha(.92); plot.Legend.OutlineColor = ScottPlot.Colors.Transparent;
        plot.Legend.ShadowColor = ScottPlot.Colors.Transparent;
        if (configuration.ShowLegend) plot.ShowLegend(configuration.LegendPosition switch { PlotLegendPosition.TopRight => Alignment.UpperRight, PlotLegendPosition.BottomLeft => Alignment.LowerLeft, PlotLegendPosition.BottomRight => Alignment.LowerRight, _ => Alignment.UpperLeft }); else plot.HideLegend();
    }
    private static string LegacyKey(OperationCurveSeries s, string id, int count) => id == "LIV" ? s.Name switch { "Po (mW)" => "power", "Vf (V)" => "voltage", _ => "" } : id == "SPECTRUM" && count == 1 ? "intensity" : "";
}

/// <summary>固定主刻度 + 次刻度；范围变化时重算，并限制过密刻度的绘制成本。</summary>
internal sealed class ConfiguredTicks(PlotAxisDefinition definition) : ITickGenerator
{
    public Tick[] Ticks { get; private set; } = [];
    public int MaxTickCount { get; set; } = 2000;
    public void Regenerate(CoordinateRange range, Edge edge, PixelLength size, SkiaSharp.SKPaint paint, LabelStyle labelStyle)
    {
        var interval = definition.TickInterval; var span = range.Max - range.Min;
        if (!double.IsFinite(span) || span <= 0) { Ticks = []; return; }
        var majorLimit = Math.Max(2, Math.Min(180, MaxTickCount / Math.Max(1, definition.MinorDivisions)));
        if (span / interval > majorLimit) interval *= Math.Ceiling(span / interval / majorLimit);
        var ticks = new NumericManual(); var first = Math.Floor(range.Min / interval) * interval;
        for (var i = 0; i <= majorLimit + 2; i++)
        {
            var v = first + i * interval; if (v > range.Max) break;
            if (v >= range.Min) ticks.AddMajor(v, definition.ShowLabels ? v.ToString(definition.TickFormat, CultureInfo.InvariantCulture) : "");
            for (var j = 1; j < definition.MinorDivisions; j++) { var minor = v + j * interval / definition.MinorDivisions; if (minor >= range.Min && minor <= range.Max) ticks.AddMinor(minor); }
        }
        ticks.Regenerate(range, edge, size, paint, labelStyle); Ticks = ticks.Ticks.Take(MaxTickCount).ToArray();
    }
}
