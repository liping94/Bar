using ScottPlot;

namespace BarChip.View.Uc;

/// <summary>Y 轴标题在同一行居中对齐各自轴线；布局前为标题预留横向间距。</summary>
internal sealed class HorizontalAxisTitles : IPanel, IRenderAction
{
    internal sealed record Entry(string AxisId, IAxis Axis, LabelStyle Label)
    {
        public string DisplayText { get; set; } = Label.Text;
    }
    private readonly List<Entry> _entries = [];
    private IAxis[] _axes = [];
    private const float Gap = 12;
    internal IReadOnlyList<Entry> Entries => _entries;
    private float RowHeight => _entries.Count == 0 ? 0 : _entries.Max(entry => entry.Label.Measure().Height) + 6;
    public bool IsVisible { get; set; } = true;
    public float MinimumSize { get; set; }
    public float MaximumSize { get; set; } = float.PositiveInfinity;
    public Edge Edge => Edge.Top;
    public bool ShowDebugInformation { get; set; }

    public void Add(string axisId, IAxis axis, string title, string font, Color color)
        => _entries.Add(new(axisId, axis, new LabelStyle
        {
            Text = title, FontName = font, FontSize = 12, ForeColor = color,
            Rotation = 0, Alignment = Alignment.UpperLeft
        }));

    public void Attach(Plot plot, IEnumerable<IAxis> axes)
    {
        _axes = axes.Where(axis => axis.IsVisible && axis.Edge is Edge.Left or Edge.Right).ToArray();
        plot.Axes.AddPanel(this);
        var layoutIndex = plot.RenderManager.RenderActions.FindIndex(action => action is ScottPlot.Rendering.RenderActions.CalculateLayout);
        plot.RenderManager.RenderActions.Insert(Math.Max(0, layoutIndex), this);
    }

    // Run before ScottPlot calculates panel offsets. This also responds to window resizing.
    void IRenderAction.Render(RenderPack rp)
    {
        // ScaledFigureRect is populated by CalculateLayout, which has not run yet.
        var figureWidth = rp.FigureRect.Width / rp.Plot.ScaleFactor;
        var titleBudget = Math.Max(16, Math.Min(200, (figureWidth - 120) / Math.Max(1, _axes.Length) - Gap));
        foreach (var entry in _entries)
        {
            var text = entry.Label.Text;
            if (entry.Label.Measure(text).Width > titleBudget)
            {
                while (text.Length > 0 && entry.Label.Measure(text + "…").Width > titleBudget) text = text[..^1];
                text += "…";
            }
            entry.DisplayText = text;
        }
        foreach (var side in new[] { Edge.Left, Edge.Right })
        {
            var axes = _axes.Where(axis => axis.Edge == side).ToArray();
            var widths = axes.Select(axis => _entries.FirstOrDefault(entry => ReferenceEquals(entry.Axis, axis)))
                .Select(entry => entry is null ? 0 : entry.Label.Measure(entry.DisplayText).Width).ToArray();
            for (var i = 0; i < axes.Length; i++)
                axes[i].MinimumSize = widths[i] / 2 + (i + 1 < axes.Length ? widths[i + 1] / 2 : 0) + Gap;
        }
    }

    public float Measure() => Math.Clamp(RowHeight + 6, MinimumSize, MaximumSize);
    public PixelRect GetPanelRect(PixelRect dataRect, float size, float offset)
        => new(dataRect.Left, dataRect.Right, dataRect.Top - offset - size, dataRect.Top - offset);

    public void Render(RenderPack rp, float size, float offset)
    {
        var band = GetPanelRect(rp.DataRect, size, offset);
        var rowHeight = RowHeight;
        foreach (var entry in _entries)
        {
            var axisOffset = rp.Layout.PanelOffsets.GetValueOrDefault(entry.Axis);
            var spine = entry.Axis.Edge == Edge.Left ? rp.DataRect.Left - axisOffset : rp.DataRect.Right + axisOffset;
            var width = entry.Label.Measure(entry.DisplayText).Width;
            entry.Label.Render(rp.Canvas, new Pixel(spine - width / 2, band.Bottom - rowHeight - 3), rp.Paint, entry.DisplayText);
        }
    }
}
