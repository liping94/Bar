using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BarChip.Language;
using BarChip.View.ViewModels;

namespace BarChip.View.Uc;

public enum CalibrationPlotKind { Timing, Deviation, Wavelength }

/// <summary>Live parameter previews. No device access and no synthetic measurements.</summary>
public sealed class CalibrationPlot : FrameworkElement
{
    private const FrameworkPropertyMetadataOptions Render = FrameworkPropertyMetadataOptions.AffectsRender;
    public static readonly DependencyProperty StationProperty = DependencyProperty.Register(nameof(Station), typeof(CalibrationStationEditor), typeof(CalibrationPlot), new FrameworkPropertyMetadata(null, Render));
    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(nameof(Revision), typeof(int), typeof(CalibrationPlot), new FrameworkPropertyMetadata(0, Render));
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(CalibrationPlotKind), typeof(CalibrationPlot), new FrameworkPropertyMetadata(CalibrationPlotKind.Timing, Render));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(CalibrationPlot), new FrameworkPropertyMetadata("", Render));
    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(nameof(EmptyText), typeof(string), typeof(CalibrationPlot), new FrameworkPropertyMetadata("", Render));
    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(CalibrationPlot), new FrameworkPropertyMetadata(Brushes.Transparent, Render));
    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(nameof(TextBrush), typeof(Brush), typeof(CalibrationPlot), new FrameworkPropertyMetadata(Brushes.Transparent, Render));
    public static readonly DependencyProperty SampleBrushProperty = DependencyProperty.Register(nameof(SampleBrush), typeof(Brush), typeof(CalibrationPlot), new FrameworkPropertyMetadata(Brushes.Transparent, Render));
    public CalibrationStationEditor? Station { get => (CalibrationStationEditor?)GetValue(StationProperty); set => SetValue(StationProperty, value); }
    public int Revision { get => (int)GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }
    public CalibrationPlotKind Kind { get => (CalibrationPlotKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string EmptyText { get => (string)GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }
    public Brush AccentBrush { get => (Brush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public Brush SampleBrush { get => (Brush)GetValue(SampleBrushProperty); set => SetValue(SampleBrushProperty, value); }
    internal int RenderedPointCount { get; private set; }

    public CalibrationPlot()
    {
        SetResourceReference(AccentBrushProperty, "AccentTextBrush");
        SetResourceReference(TextBrushProperty, "TextSecondaryBrush");
        SetResourceReference(SampleBrushProperty, "SuccessBrush");
        ClipToBounds = true;
    }
    private static Brush Fade(Brush brush, double opacity) { var clone = brush.CloneCurrentValue(); clone.Opacity *= opacity; clone.Freeze(); return clone; }
    private void Text(DrawingContext dc, string text, double x, double y, double width = 90, TextAlignment alignment = TextAlignment.Left, Brush? brush = null)
    {
        if (width < 1 || !double.IsFinite(x + y + width)) return;
        var value = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei UI"), 10, brush ?? TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = width, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = alignment };
        dc.DrawText(value, new Point(x, y));
    }
    private void Empty(DrawingContext dc) => Text(dc, EmptyText, 0, ActualHeight / 2 - 7, ActualWidth, TextAlignment.Center);
    private static string Number(double value) => value.ToString("0.###", CultureInfo.CurrentCulture);
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc); RenderedPointCount = 0;
        if (Station is null || ActualWidth < 120 || ActualHeight < 50) return;
        if (Kind == CalibrationPlotKind.Timing) Timing(dc, Station);
        else if (Kind == CalibrationPlotKind.Deviation) Deviation(dc, Station);
        else Wavelength(dc, Station);
    }

    private void Timing(DrawingContext dc, CalibrationStationEditor station)
    {
        double Value(string key) => station.Number(key).Value ?? double.NaN;
        var current = Value("Current"); var delay = Value("SamplingDelay"); var integration = Value("IntegrationTime");
        var period = Value(station.IsPulse ? "PulsePeriod" : "ContinuousPeriod");
        var width = Value("PulseWidth"); var ramp = Value("BufferTime") * 1000;
        var end = Math.Max(period * 2, delay + integration);
        if (station.IsContinuous) end = Math.Max(end, ramp * 1.3);
        end *= 1.06;
        if (!double.IsFinite(current + delay + integration + period + end) || current < 0 || delay < 0 || integration <= 0 || period <= 0 ||
            (station.IsPulse && (!double.IsFinite(width) || width <= 0 || width >= period)) ||
            (station.IsContinuous && (!double.IsFinite(ramp) || ramp < 0))) { Empty(dc); return; }
        var left = 46d; var right = ActualWidth - 12; var top = 13d; var bottom = ActualHeight - 23;
        double X(double time) => left + (right - left) * Math.Clamp(time / end, 0, 1);
        var high = current == 0 ? bottom : top + 6;
        var axis = new Pen(Fade(TextBrush, .3), 1);
        dc.DrawLine(axis, new(left, bottom), new(right, bottom));
        dc.DrawRectangle(Fade(SampleBrush, .12), null, new Rect(X(delay), top, Math.Max(0, X(delay + integration) - X(delay)), bottom - top));
        dc.DrawLine(new Pen(Fade(SampleBrush, .65), 2), new(X(delay), bottom + 1), new(X(delay + integration), bottom + 1));
        var pen = new Pen(AccentBrush, 1.7);
        if (station.IsContinuous)
        {
            dc.DrawLine(pen, new(left, bottom), new(X(ramp), high));
            dc.DrawLine(pen, new(X(ramp), high), new(right, high)); RenderedPointCount = 3;
        }
        else if (end / period > 160)
        {
            // At this scale individual pulses cannot be resolved; render their envelope.
            dc.DrawRectangle(Fade(AccentBrush, .16), null, new Rect(left, high, right - left, Math.Max(.5, bottom - high)));
            dc.DrawLine(pen, new(left, high), new(right, high)); RenderedPointCount = 2;
        }
        else
        {
            for (var t = 0d; t < end; t += period)
            {
                dc.DrawLine(pen, new(X(t), bottom), new(X(t), high));
                dc.DrawLine(pen, new(X(t), high), new(X(t + width), high));
                dc.DrawLine(pen, new(X(t + width), high), new(X(t + width), bottom));
                dc.DrawLine(pen, new(X(t + width), bottom), new(X(t + period), bottom)); RenderedPointCount += 4;
            }
        }
        Text(dc, "mA", 0, 0, 40); Text(dc, Number(current), 0, high - 3, 40);
        Text(dc, "0", left, bottom + 7, 30);
        var unit = end >= 10000 ? "ms" : "μs"; var divisor = end >= 10000 ? 1000 : 1;
        Text(dc, Number(end / divisor) + " " + unit, right - 100, bottom + 7, 100, TextAlignment.Right);
    }

    internal static (double Before, double After)? RelativeError(CalibrationStationEditor station, CalibrationMeasurement row)
    {
        if (row.Measured.Value is not > 0 || row.Standard.Value is not > 0 || row.Coefficient.Value is not > 0) return null;
        var saved = row.Coefficient.Key switch { "FrontCoefficient" => station.Saved.FrontCoefficient, "BackCoefficient" => station.Saved.BackCoefficient, _ => station.Saved.VoltageCoefficient };
        var before = row.Measured.Value.Value * saved / row.Standard.Value.Value - 1;
        var after = row.Measured.Value.Value * row.Coefficient.Value.Value / row.Standard.Value.Value - 1;
        return double.IsFinite(before) && double.IsFinite(after) ? (before, after) : null;
    }
    private void Deviation(DrawingContext dc, CalibrationStationEditor station)
    {
        var values = station.Measurements.Select(row => RelativeError(station, row)).ToArray();
        if (values.All(v => v is null)) { Empty(dc); return; }
        var maximum = values.Where(v => v.HasValue).SelectMany(v => new[] { Math.Abs(v!.Value.Before), Math.Abs(v.Value.After) }).DefaultIfEmpty(.02).Max();
        var scale = Math.Max(.02, maximum) * 1.12;
        if (!double.IsFinite(scale)) { Empty(dc); return; }
        var left = Math.Min(90, ActualWidth * .25); var right = ActualWidth - 20;
        var step = (ActualHeight - 27) / 3; var center = (left + right) / 2;
        double X(double value) => center + value / scale * (right - left) / 2;
        var guide = new Pen(Fade(TextBrush, .25), 1) { DashStyle = DashStyles.Dash };
        dc.DrawLine(guide, new(center, 3), new(center, ActualHeight - 23));
        for (var i = 0; i < 3; i++)
        {
            var y = (i + .5) * step;
            Text(dc, LangService.Instance.GetValue(station.Measurements[i].LabelKey), 0, y - 7, left - 8);
            if (values[i] is not { } value) { Text(dc, "—", center - 12, y - 7, 24, TextAlignment.Center); continue; }
            dc.DrawLine(new Pen(Fade(TextBrush, .5), 1.5), new(X(value.Before), y), new(X(value.After), y));
            dc.DrawEllipse(null, new Pen(TextBrush, 1.5), new(X(value.Before), y), 3.5, 3.5);
            dc.DrawEllipse(AccentBrush, null, new(X(value.After), y), 3.5, 3.5); RenderedPointCount += 2;
        }
        Text(dc, (-scale).ToString("0.#%", CultureInfo.CurrentCulture), left, ActualHeight - 17, 70);
        Text(dc, "0", center - 10, ActualHeight - 17, 20, TextAlignment.Center);
        Text(dc, scale.ToString("+0.#%", CultureInfo.CurrentCulture), right - 70, ActualHeight - 17, 70, TextAlignment.Right);
    }
    private void Wavelength(DrawingContext dc, CalibrationStationEditor station)
    {
        var points = station.Wavelengths;
        if (points.Count == 0) { Empty(dc); return; }
        var max = points.Where(p => p.Offset.Value.HasValue).Select(p => Math.Abs(p.Offset.Value!.Value)).DefaultIfEmpty(0).Max();
        var scale = Math.Max(.1, max) * 1.25;
        if (!double.IsFinite(scale)) { Empty(dc); return; }
        var left = 46d; var right = ActualWidth - 18; var top = 14d; var bottom = ActualHeight - 25;
        var center = (top + bottom) / 2;
        dc.DrawLine(new Pen(Fade(TextBrush, .3), 1), new(left, center), new(right, center));
        Text(dc, "nm", 0, 0, 40);
        Text(dc, Number(scale), 0, top - 5, 42); Text(dc, "0", 0, center - 7, 42); Text(dc, Number(-scale), 0, bottom - 9, 42);
        var stride = Math.Max(1, (int)Math.Ceiling(points.Count / 7d));
        for (var i = 0; i < points.Count; i++)
        {
            var x = points.Count == 1 ? (left + right) / 2 : left + (right - left) * i / (points.Count - 1);
            if (points[i].Offset.Value is { } value)
            {
                var y = center - value / scale * (bottom - top) / 2;
                dc.DrawLine(new Pen(Fade(AccentBrush, .55), 2), new(x, center), new(x, y));
                dc.DrawEllipse(AccentBrush, null, new(x, y), 3, 3); RenderedPointCount++;
            }
            if (i % stride == 0 || i == points.Count - 1) Text(dc, (i + 1).ToString("00"), x - 14, bottom + 7, 28, TextAlignment.Center);
        }
    }
}
