using ScottPlot;

namespace BarChip.View.Uc;

/// <summary>
/// Y 轴标题在同一行居中对齐各自轴线；布局前为标题预留横向间距。
/// </summary>
internal sealed class HorizontalAxisTitles : IPanel, IRenderAction
{
    /// <summary>
    /// 关联坐标轴与横向标题的绘制条目。
    /// </summary>
    /// <param name="AxisId">坐标轴标识。</param>
    /// <param name="Axis">坐标轴。</param>
    /// <param name="Label">显示标签。</param>
    internal sealed record Entry(string AxisId, IAxis Axis, LabelStyle Label)
    {
        /// <summary>
        /// 界面显示文本。
        /// </summary>
        public string DisplayText { get; set; } = Label.Text;
    }
    private readonly List<Entry> _entries = [];
    private IAxis[] _axes = [];
    private const float Gap = 12;
    /// <summary>
    /// 条目集合。
    /// </summary>
    internal IReadOnlyList<Entry> Entries => _entries;
    /// <summary>
    /// 当前行高度。
    /// </summary>
    private float RowHeight => _entries.Count == 0 ? 0 : _entries.Max(entry => entry.Label.Measure().Height) + 6;
    /// <summary>
    /// 是否可见。
    /// </summary>
    public bool IsVisible { get; set; } = true;
    /// <summary>
    /// 最小尺寸。
    /// </summary>
    public float MinimumSize { get; set; }
    /// <summary>
    /// 最大尺寸。
    /// </summary>
    public float MaximumSize { get; set; } = float.PositiveInfinity;
    /// <summary>
    /// 图表边缘位置。
    /// </summary>
    public Edge Edge => Edge.Top;
    /// <summary>
    /// 是否显示调试信息。
    /// </summary>
    public bool ShowDebugInformation { get; set; }

    /// <summary>
    /// 添加一个配置条目。
    /// </summary>
    /// <param name="axisId">坐标轴标识。</param>
    /// <param name="axis">坐标轴。</param>
    /// <param name="title">标题。</param>
    /// <param name="font">字体名称。</param>
    /// <param name="color">颜色。</param>
    public void Add(string axisId, IAxis axis, string title, string font, Color color)
        => _entries.Add(new(axisId, axis, new LabelStyle
        {
            Text = title, FontName = font, FontSize = 12, ForeColor = color,
            Rotation = 0, Alignment = Alignment.UpperLeft
        }));

    /// <summary>
    /// 将横向纵轴标题绘制器附加到图表。
    /// </summary>
    /// <param name="plot">ScottPlot 图表对象。</param>
    /// <param name="axes">坐标轴配置集合。</param>
    public void Attach(Plot plot, IEnumerable<IAxis> axes)
    {
        _axes = axes.Where(axis => axis.IsVisible && axis.Edge is Edge.Left or Edge.Right).ToArray();
        plot.Axes.AddPanel(this);
        var layoutIndex = plot.RenderManager.RenderActions.FindIndex(action => action is ScottPlot.Rendering.RenderActions.CalculateLayout);
        plot.RenderManager.RenderActions.Insert(Math.Max(0, layoutIndex), this);
    }

    // Run before ScottPlot calculates panel offsets. This also responds to window resizing.
    /// <summary>
    /// 在轴上方横向绘制纵轴标题。
    /// </summary>
    /// <param name="rp">图表渲染上下文。</param>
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

    /// <summary>
    /// 测量纵轴标题占用的绘图空间。
    /// </summary>
    /// <returns>横向轴标题所需的面板空间。</returns>
    public float Measure() => Math.Clamp(RowHeight + 6, MinimumSize, MaximumSize);
    /// <summary>
    /// 获取绘图区域矩形。
    /// </summary>
    /// <param name="dataRect">数据绘制区域。</param>
    /// <param name="size">缓冲区或绘制区域的尺寸。</param>
    /// <param name="offset">跳过的记录数。</param>
    /// <returns>用于绘图的像素矩形。</returns>
    public PixelRect GetPanelRect(PixelRect dataRect, float size, float offset)
        => new(dataRect.Left, dataRect.Right, dataRect.Top - offset - size, dataRect.Top - offset);

    /// <summary>
    /// 在轴上方横向绘制纵轴标题。
    /// </summary>
    /// <param name="rp">图表渲染上下文。</param>
    /// <param name="size">缓冲区或绘制区域的尺寸。</param>
    /// <param name="offset">跳过的记录数。</param>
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
