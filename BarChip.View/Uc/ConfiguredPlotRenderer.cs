using System.Globalization;
using System.IO;
using BarChip.Flow;
using BarChip.View.Models;
using ScottPlot;
using ScottPlot.AxisPanels;
using ScottPlot.Grids;
using ScottPlot.TickGenerators;

namespace BarChip.View.Uc;

/// <summary>
/// 把纯参数快照映射为当前 Plot 专有的轴与曲线，不修改共享参数。
/// </summary>
internal sealed class ConfiguredPlotRenderer
{
    private readonly List<IAxis> _additional = new();
    private readonly List<ConfiguredAxisBounds> _bounds = new();
    private Dictionary<string, IAxis> _axes = new();
    private HorizontalAxisTitles? _horizontalTitles;
    /// <summary>
    /// 坐标轴配置集合。
    /// </summary>
    internal IReadOnlyDictionary<string, IAxis> Axes => _axes;
    /// <summary>
    /// 横向显示的纵轴标题。
    /// </summary>
    internal IReadOnlyList<HorizontalAxisTitles.Entry> HorizontalTitles => _horizontalTitles?.Entries ?? [];
    /// <summary>
    /// 失效的数据来源集合。
    /// </summary>
    internal string MissingSources { get; private set; } = "";
    private static readonly Lazy<string> Font = new(ResolveFont);
    /// <summary>
    /// 选择适合当前环境的图表文字字体。
    /// </summary>
    /// <returns>可用于图表标签的字体名称。</returns>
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
    /// <summary>
    /// 根据轴、Series 和数据来源配置绘制曲线。
    /// </summary>
    /// <param name="plot">ScottPlot 图表对象。</param>
    /// <param name="configuration">配置信息。</param>
    /// <param name="data">运行数据。</param>
    /// <param name="surface">绘制区域。</param>
    /// <param name="foreground">文字或线条前景色。</param>
    /// <param name="resetRanges">是否重新计算坐标范围。</param>
    /// <param name="showHeading">是否显示配置标题。</param>
    internal void Draw(Plot plot, PlotTypeDefinition configuration, IReadOnlyList<OperationCurveSeries> data, Color surface, Color foreground, bool resetRanges, bool showHeading)
    {
        var previous = _axes.ToDictionary(p => p.Key, p => (p.Value.Min, p.Value.Max));
        foreach (var rule in _bounds) plot.Axes.Rules.Remove(rule);
        _bounds.Clear();
        plot.Clear(); foreach (var axis in _additional) plot.Axes.Remove(axis); _additional.Clear(); _axes = new();
        if (_horizontalTitles is not null)
        {
            plot.Axes.Remove(_horizontalTitles);
            plot.RenderManager.RenderActions.Remove(_horizontalTitles);
        }
        _horizontalTitles = new();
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
        foreach (var a in standard.Values) { a.IsVisible = false; a.MinimumSize = 0; }
        var used = new HashSet<PlotAxisPosition>();
        foreach (var definition in configuration.Axes)
        {
            IAxis a;
            if (used.Add(definition.Position)) a = standard[definition.Position];
            else { a = definition.Position switch { PlotAxisPosition.Bottom => plot.Axes.AddBottomAxis(), PlotAxisPosition.Top => plot.Axes.AddTopAxis(), PlotAxisPosition.Left => plot.Axes.AddLeftAxis(), _ => plot.Axes.AddRightAxis() }; _additional.Add(a); }
            _axes.Add(definition.Id, a); a.IsVisible = definition.Visible;
            if (!definition.AutoRange)
            {
                var rule = new ConfiguredAxisBounds(a, definition.Minimum, definition.Maximum);
                _bounds.Add(rule); plot.Axes.Rules.Add(rule);
            }
            var panel = (AxisBase)a;
            var horizontalTitle = definition.Direction == PlotAxisDirection.Y && definition.TitleDisplay == PlotAxisTitleDisplay.HorizontalAbove;
            panel.LabelText = horizontalTitle ? "" : definition.Title;
            panel.LabelRotation = definition.Position switch { PlotAxisPosition.Left => 270, PlotAxisPosition.Right => 90, _ => 0 };
            panel.LabelAlignment = Alignment.MiddleCenter;
            panel.LabelFontName = Font.Value; panel.LabelFontSize = 12; panel.LabelBold = false;
            if (horizontalTitle && definition.Visible && !string.IsNullOrWhiteSpace(definition.Title))
                _horizontalTitles.Add(definition.Id, a, definition.Title, Font.Value, Color.FromHex(definition.Color));
            a.TickLabelStyle.FontName = Font.Value; a.TickLabelStyle.FontSize = 10;
            panel.Color(Color.FromHex(definition.Color));
            a.TickGenerator = definition.AutomaticTicks ? new NumericAutomatic { LabelFormatter = v => definition.ShowLabels ? v.ToString(definition.TickFormat, CultureInfo.InvariantCulture) : "", MinorTickGenerator = new EvenlySpacedMinorTickGenerator(Math.Max(0, definition.MinorDivisions - 1)) } : new ConfiguredTicks(definition);
        }
        if (_horizontalTitles.Entries.Count > 0) _horizontalTitles.Attach(plot, _axes.Values);
        var keyedData = data.Where(series => !string.IsNullOrWhiteSpace(series.SourceKey)).ToArray();
        var duplicateKeys = keyedData.GroupBy(series => series.SourceKey!, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        var sources = keyedData.Where(series => !duplicateKeys.Contains(series.SourceKey) && series.X is { Length: > 0 } && series.Y is not null && series.X.Length == series.Y.Length && series.X.All(double.IsFinite) && series.Y.All(double.IsFinite))
            .GroupBy(series => series.SourceKey!, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var missing = configuration.Series.Where(s => s.Visible && !sources.ContainsKey(s.SourceKey)).Select(s => s.SourceKey).Distinct().ToArray();
        var issues = new List<string>();
        if (duplicateKeys.Length > 0) issues.Add(BarChip.Language.LangService.Instance.GetValue("UiDuplicateDataKeys") + string.Join("、", duplicateKeys));
        if (data.Count > keyedData.Length) issues.Add(BarChip.Language.LangService.Instance.GetValue("UiChartDataIsMissingSourceKey"));
        foreach (var source in keyedData)
        {
            if (source.X is null || source.Y is null || source.X.Length != source.Y.Length)
                issues.Add(BarChip.Language.LangService.Instance.Format("UiXYLengthMismatchForDataKey0", source.SourceKey));
            else if (source.X.Length == 0) issues.Add(BarChip.Language.LangService.Instance.Format("UiDataKey0IsEmpty", source.SourceKey));
            else if (!source.X.All(double.IsFinite) || !source.Y.All(double.IsFinite))
                issues.Add(BarChip.Language.LangService.Instance.Format("UiDataKey0ContainsNonFiniteValues", source.SourceKey));
        }
        if (missing.Length > 0 && data.Count > 0) issues.Add(BarChip.Language.LangService.Instance.GetValue("UiMissingValidData") + string.Join("、", missing));
        MissingSources = string.Join("；", issues);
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
        ConstrainRanges();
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
    /// <summary>
    /// 统一约束所有已配置坐标轴的显示范围。
    /// </summary>
    internal void ConstrainRanges()
    {
        foreach (var rule in _bounds) rule.Constrain();
    }
}

/// <summary>
/// 手动范围同时作为交互边界；平移到边界时保留当前缩放跨度。
/// </summary>
/// <param name="axis">坐标轴。</param>
/// <param name="minimum">范围下限。</param>
/// <param name="maximum">范围上限。</param>
internal sealed class ConfiguredAxisBounds(IAxis axis, double minimum, double maximum) : IAxisRule
{
    /// <summary>
    /// 将配置中的轴范围应用到运行坐标轴。
    /// </summary>
    /// <param name="rp">图表渲染上下文。</param>
    /// <param name="beforeLayout">是否在布局之前执行。</param>
    public void Apply(RenderPack rp, bool beforeLayout) => Constrain();
    /// <summary>
    /// 将请求范围约束在配置允许的边界内。
    /// </summary>
    internal void Constrain()
    {
        var span = axis.Max - axis.Min;
        if (!double.IsFinite(axis.Min) || !double.IsFinite(axis.Max) || span <= 0 || span >= maximum - minimum)
            axis.Range.Set(minimum, maximum);
        else
        {
            var start = Math.Clamp(axis.Min, minimum, maximum - span);
            axis.Range.Set(start, Math.Min(maximum, start + span));
        }
    }
}

/// <summary>
/// 固定主刻度 + 次刻度；范围变化时重算，并限制过密刻度的绘制成本。
/// </summary>
/// <param name="definition">配置定义。</param>
internal sealed class ConfiguredTicks(PlotAxisDefinition definition) : ITickGenerator
{
    /// <summary>
    /// 刻度集合。
    /// </summary>
    public Tick[] Ticks { get; private set; } = [];
    /// <summary>
    /// 允许绘制的最大刻度数量。
    /// </summary>
    public int MaxTickCount { get; set; } = 2000;
    /// <summary>
    /// 根据轴范围和刻度配置重新生成刻度。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="edge">图表边缘位置。</param>
    /// <param name="size">缓冲区或绘制区域的尺寸。</param>
    /// <param name="paint">绘图画笔。</param>
    /// <param name="labelStyle">标签绘制样式。</param>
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
