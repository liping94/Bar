using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using BarChip.Language;
using BarChip.View.ViewModels;

namespace BarChip.View.Uc;

/// <summary>使用当前参数绘制 SOA 电流阶梯和脉冲时序示意。</summary>
public sealed class SoaParameterPreview : FrameworkElement
{
    public static readonly DependencyProperty SweepProperty = DependencyProperty.Register(nameof(Sweep), typeof(SoaSweepPreview),
        typeof(SoaParameterPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DutyProperty = DependencyProperty.Register(nameof(Duty), typeof(double?),
        typeof(SoaParameterPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush),
        typeof(SoaParameterPreview), new FrameworkPropertyMetadata(Brushes.Blue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(nameof(TextBrush), typeof(Brush),
        typeof(SoaParameterPreview), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public SoaSweepPreview? Sweep { get => (SoaSweepPreview?)GetValue(SweepProperty); set => SetValue(SweepProperty, value); }
    public double? Duty { get => (double?)GetValue(DutyProperty); set => SetValue(DutyProperty, value); }
    public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    public SoaParameterPreview()
    {
        SetResourceReference(LineBrushProperty, "AccentTextBrush");
        SetResourceReference(TextBrushProperty, "TextSecondaryBrush");
        WeakEventManager<LangService, EventArgs>.AddHandler(LangService.Instance, nameof(LangService.LanguageChanged), OnLanguageChanged);
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (Sweep is { } sweep && ActualWidth >= 120 && ActualHeight >= 75) DrawSweep(drawing, sweep);
        else if (Duty is { } duty && ActualWidth > 4 && ActualHeight > 4) DrawTiming(drawing, duty);
    }

    private void DrawSweep(DrawingContext drawing, SoaSweepPreview sweep)
    {
        var labels = Enumerable.Range(0, 5).Select(index => Label(
            (sweep.Start + (sweep.End - sweep.Start) * (index / 4d)).ToString("G6", CultureInfo.CurrentCulture))).ToArray();
        var left = Math.Min(ActualWidth * .34, Math.Max(29, labels.Max(label => label.Width) + 8));
        var right = ActualWidth - 8;
        const double top = 23;
        var bottom = ActualHeight - 24;
        var grid = new Pen(TextBrush, 1);
        double Y(double fraction) => bottom - (bottom - top) * fraction;

        drawing.PushOpacity(.24);
        for (var index = 0; index < labels.Length; index++)
        {
            var y = Y(index / 4d);
            var x = left + (right - left) * index / 4d;
            drawing.DrawLine(grid, new(left, y), new(right, y));
            drawing.DrawLine(grid, new(x, top), new(x, bottom));
        }
        drawing.Pop();

        for (var index = 0; index < labels.Length; index++)
        {
            var label = labels[index];
            label.MaxTextWidth = left - 7;
            label.TextAlignment = TextAlignment.Right;
            drawing.DrawText(label, new(0, Y(index / 4d) - label.Height / 2));
        }
        drawing.DrawText(Label(LangService.Instance.GetValue("SoaCurrentAxis")), new(0, 3));
        drawing.DrawText(Label("1"), new(left, bottom + 6));
        var axis = Label(LangService.Instance.GetValue("SoaPointAxis"));
        drawing.DrawText(axis, new((left + right - axis.Width) / 2, bottom + 6));
        if (sweep.Count > 1)
        {
            var count = Label(sweep.Count.ToString("G", CultureInfo.CurrentCulture));
            count.MaxTextWidth = (right - left) * .35;
            count.TextAlignment = TextAlignment.Right;
            drawing.DrawText(count, new(right - count.MaxTextWidth, bottom + 6));
        }

        // 限制绘图段数，末点始终使用不越过终点的最后一个采样值。
        var steps = Math.Min(sweep.Count - 1, 16);
        var points = new List<Point> { new(left, bottom) };
        for (var index = 1; index <= steps; index++)
        {
            var position = Math.Round((sweep.Count - 1) * (index / (double)steps));
            var x = left + (right - left) * (position / (sweep.Count - 1));
            var y = Y(Math.Min(1, position * sweep.Step / (sweep.End - sweep.Start)));
            points.Add(new Point(x, points[^1].Y));
            points.Add(new Point(x, y));
        }
        var end = points[^1];
        var line = new StreamGeometry();
        using (var context = line.Open())
        {
            context.BeginFigure(points[0], true, false);
            context.PolyLineTo(points.Skip(1).ToArray(), true, false);
            context.LineTo(new Point(end.X, bottom), false, false);
        }
        drawing.PushOpacity(.16);
        drawing.DrawGeometry(LineBrush, null, line);
        drawing.Pop();
        drawing.DrawGeometry(null, new Pen(LineBrush, 1.6), line);
        drawing.DrawEllipse(LineBrush, null, end, 3, 3);
    }

    private void DrawTiming(DrawingContext drawing, double duty)
    {
        var pen = new Pen(LineBrush, 1.4);
        if (duty >= 1)
        {
            drawing.DrawLine(pen, new(1, ActualHeight / 2), new(ActualWidth - 1, ActualHeight / 2));
            return;
        }
        var period = (ActualWidth - 2) / 2;
        var top = ActualHeight * .25;
        var bottom = ActualHeight * .75;
        for (var i = 0; i < 2; i++)
        {
            var start = 1 + i * period;
            var falling = start + period * duty;
            if (i > 0) drawing.DrawLine(pen, new(start, bottom), new(start, top));
            drawing.DrawLine(pen, new(start, top), new(falling, top));
            drawing.DrawLine(pen, new(falling, top), new(falling, bottom));
            drawing.DrawLine(pen, new(falling, bottom), new(start + period, bottom));
        }
    }

    private FormattedText Label(string text) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
        11, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
    { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
}
