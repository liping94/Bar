using ScottPlot;

namespace BarChip.View.Uc;

/// <summary>
/// Y 轴标题在同一行居中对齐各自轴线；布局前统一安排同侧 Y 轴的横向间距。
/// </summary>
/// <param name="axisSpacing">同侧轴线的最小水平间距；0 表示按标题自动计算。</param>
internal sealed class HorizontalAxisTitles(double axisSpacing = 0) : IPanel, IRenderAction
{
    /// <summary>
    /// 关联坐标轴与横向标题的绘制条目。
    /// </summary>
    /// <param name="AxisId">坐标轴标识。</param>
    /// <param name="Axis">坐标轴。</param>
    /// <param name="Label">显示标签。</param>
    /// <param name="FontSize">配置中的标题字号，不随自适应缩小而改变。</param>
    internal sealed record Entry(string AxisId, IAxis Axis, LabelStyle Label, float FontSize)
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
    private float RowHeight => _entries.Where(entry => entry.DisplayText.Length > 0)
        .Select(entry => entry.Label.Measure(entry.DisplayText).Height + 6).DefaultIfEmpty(0).Max();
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
    /// <param name="fontSize">标题字号。</param>
    /// <param name="color">颜色。</param>
    public void Add(string axisId, IAxis axis, string title, string font, float fontSize, Color color)
        => _entries.Add(new(axisId, axis, new LabelStyle
        {
            Text = title, FontName = font, FontSize = fontSize, ForeColor = color,
            Rotation = 0, Alignment = Alignment.UpperLeft
        }, fontSize));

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
            // 每次从配置字号重新测量，窗口放大后能够恢复字号，不会逐帧累积缩小。
            entry.Label.FontSize = entry.FontSize;
            // 手动收紧同侧轴时先缩小标题，尽量完整保留单位文字。
            // 单侧仅有一根轴时没有轴间距，保持原来的标题宽度。
            var budget = axisSpacing > 0 && _axes.Count(axis => axis.Edge == entry.Axis.Edge) > 1
                ? Math.Min(titleBudget, Math.Max(0, (float)axisSpacing - 6)) : titleBudget;
            var text = entry.Label.Text;
            var width = entry.Label.Measure(text).Width;
            if (width > budget)
            {
                // 最低自动缩到 8px；用户主动设置了更小字号时尊重该设置。
                var minimumFontSize = Math.Min(8, entry.FontSize);
                entry.Label.FontSize = (float)Math.Clamp(entry.FontSize * budget / width, minimumFontSize, entry.FontSize);
                // 字体测量可能有像素取整，重新测量后微调，避免刚好超过预算就被省略。
                while (entry.Label.FontSize > minimumFontSize && entry.Label.Measure(text).Width > budget)
                    entry.Label.FontSize = Math.Max(minimumFontSize, entry.Label.FontSize - .25f);
            }
            if (entry.Label.Measure(text).Width > budget)
            {
                while (text.Length > 0 && entry.Label.Measure(text + "…").Width > budget) text = text[..^1];
                text = entry.Label.Measure("…").Width <= budget ? text + "…" : "";
            }
            entry.DisplayText = text;
        }
        foreach (var side in new[] { Edge.Left, Edge.Right })
        {
            var axes = _axes.Where(axis => axis.Edge == side).ToArray();
            var widths = axes.Select(axis => _entries.FirstOrDefault(entry => ReferenceEquals(entry.Axis, axis)))
                .Select(entry => entry is null ? 0 : entry.Label.Measure(entry.DisplayText).Width).ToArray();
            for (var i = 0; i < axes.Length; i++)
            {
                // 只约束相邻轴的最小距离，仍让 ScottPlot 为刻度和竖排标题保留必要空间。
                // 最外侧不计入轴间距，只保留标题伸出轴线的部分，避免额外挤压绘图区。
                axes[i].MinimumSize = axisSpacing > 0
                    ? i + 1 < axes.Length ? (float)axisSpacing : widths[i] > 0 ? widths[i] / 2 + Gap : 0
                    : widths[i] / 2 + (i + 1 < axes.Length ? widths[i + 1] / 2 : 0) + Gap;
            }
        }
    }

    /// <summary>
    /// 测量纵轴标题占用的绘图空间。
    /// </summary>
    /// <returns>横向轴标题所需的面板空间。</returns>
    public float Measure() => Math.Clamp(RowHeight > 0 ? RowHeight + 6 : 0, MinimumSize, MaximumSize);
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
        foreach (var entry in _entries)
        {
            if (entry.DisplayText.Length == 0) continue;
            var axisOffset = rp.Layout.PanelOffsets.GetValueOrDefault(entry.Axis);
            var spine = entry.Axis.Edge == Edge.Left ? rp.DataRect.Left - axisOffset : rp.DataRect.Right + axisOffset;
            var measured = entry.Label.Measure(entry.DisplayText);
            // 不同字号共用底边，各标题始终贴近自己的轴线并水平居中。
            entry.Label.Render(rp.Canvas, new Pixel(spine - measured.Width / 2, band.Bottom - measured.Height - 9), rp.Paint, entry.DisplayText);
        }
    }
}
