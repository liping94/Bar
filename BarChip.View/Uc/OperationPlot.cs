using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.Flow;
using BarChip.View.Services;
using ScottPlot.WPF;

namespace BarChip.View.Uc;

/// <summary>ScottPlot 的视图适配器；ViewModel 仅提供曲线数据，不持有图表控件。</summary>
public sealed class OperationPlot : ContentControl
{
   private WpfPlot? _plot;
   private ScrollViewer? _scroller;
   private ScrollContentPresenter? _viewport;
   private DispatcherOperation? _pending;
   private bool _autoscale;
   internal static int CreatedCount { get; private set; }
   internal static int LiveCount { get; private set; }
   internal int DrawCount { get; private set; }
   public OperationPlot()
   {
      Loaded += OnLoaded;
      Unloaded += OnUnloaded;
      SizeChanged += (_, _) => Schedule(false);
      IsVisibleChanged += (_, _) => Schedule(false);
      DataContextChanged += (_, _) => { Release(); Schedule(true); };
   }

   private void OnLoaded(object sender, RoutedEventArgs e)
   {
      DetachViewport();
      for (DependencyObject? ancestor = VisualTreeHelper.GetParent(this); ancestor is not null; ancestor = VisualTreeHelper.GetParent(ancestor))
      {
         if (ancestor is ScrollContentPresenter presenter) _viewport ??= presenter;
         if (ancestor is ScrollViewer scroller) { _scroller = scroller; break; }
      }
      if (_scroller is not null) _scroller.ScrollChanged += OnScroll;
      Schedule(true);
   }
   private void OnUnloaded(object sender, RoutedEventArgs e)
   {
      _pending?.Abort(); _pending = null;
      DetachViewport(); Release();
   }
   private void DetachViewport()
   {
      if (_scroller is not null) _scroller.ScrollChanged -= OnScroll;
      _scroller = null; _viewport = null;
   }
   private void OnScroll(object sender, ScrollChangedEventArgs e) => Schedule(false);
   private bool InViewport()
   {
      if (!IsLoaded || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return false;
      if (_viewport is null) return true;
      try { return TransformToAncestor(_viewport).TransformBounds(new Rect(RenderSize)).IntersectsWith(new Rect(_viewport.RenderSize)); }
      catch (InvalidOperationException) { return false; }
   }
   private void Release()
   {
      if (_plot is null) return;
      _plot.Plot.Clear(); Content = null;
      _plot.Plot.Dispose();
      _plot = null; LiveCount--;
   }

   public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(nameof(Series),
      typeof(IReadOnlyList<OperationCurveSeries>), typeof(OperationPlot), new PropertyMetadata(null, DataChanged));
   public static readonly DependencyProperty XLabelProperty = DependencyProperty.Register(nameof(XLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty YLabelProperty = DependencyProperty.Register(nameof(YLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(nameof(Surface), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Transparent, ThemeChanged));
   public static readonly DependencyProperty AxisBrushProperty = DependencyProperty.Register(nameof(AxisBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Gray, ThemeChanged));
   public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.SlateBlue, ThemeChanged));
   public IReadOnlyList<OperationCurveSeries>? Series { get => (IReadOnlyList<OperationCurveSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
   public string XLabel { get => (string)GetValue(XLabelProperty); set => SetValue(XLabelProperty, value); }
   public string YLabel { get => (string)GetValue(YLabelProperty); set => SetValue(YLabelProperty, value); }
   public Brush Surface { get => (Brush)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
   public Brush AxisBrush { get => (Brush)GetValue(AxisBrushProperty); set => SetValue(AxisBrushProperty, value); }
   public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
   internal WpfPlot? PlotControl => _plot;
   private static void DataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((OperationPlot)d).Schedule(true);
   private static void ThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((OperationPlot)d).Schedule(false);
   private void Schedule(bool autoscale)
   {
      _autoscale |= autoscale;
      if (!IsLoaded || _pending is { Status: DispatcherOperationStatus.Pending }) return;
      _pending = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
      {
         _pending = null;
         if (!InViewport() || Series?.Any(s => s.X.Length > 0 && s.X.Length == s.Y.Length) != true) { Release(); return; }
         var scale = _autoscale || _plot is null; _autoscale = false;
         if (_plot is null) { _plot = new WpfPlot(); Content = _plot; CreatedCount++; LiveCount++; }
         Draw(scale);
      }));
   }
   private static ScottPlot.Color Color(Brush brush) => brush is SolidColorBrush b
      ? new ScottPlot.Color(b.Color.R, b.Color.G, b.Color.B, b.Color.A) : ScottPlot.Colors.Transparent;
   private void Draw(bool autoscale)
   {
      if (_plot is null) return;
      var plot = _plot.Plot;
      plot.Clear();
      plot.FigureBackground.Color = Color(Surface);
      plot.DataBackground.Color = Color(Surface);
      plot.Axes.Color(Color(AxisBrush));
      plot.Grid.MajorLineColor = Color(AxisBrush).WithAlpha(.12);
      plot.XLabel(XLabel); plot.YLabel(YLabel);
      plot.Axes.Bottom.Label.FontSize = plot.Axes.Left.Label.FontSize = plot.Axes.Right.Label.FontSize = 12;
      plot.Axes.Right.Label.Text = Series?.Any(s => s.RightAxis) == true ? "V" : "";
      plot.Legend.FontName = "Microsoft YaHei";
      plot.Legend.BackgroundColor = Color(Surface);
      plot.Legend.FontColor = Color(AxisBrush);
      if (Series?.Count > 1) plot.ShowLegend(); else plot.HideLegend();
      foreach (var series in Series ?? Array.Empty<OperationCurveSeries>())
      {
         if (series.X.Length == 0 || series.X.Length != series.Y.Length) continue;
         var line = plot.Add.Scatter(series.X, series.Y);
         line.MarkerSize = 0; line.LineWidth = 1.6f;
         line.Color = series.RightAxis ? ScottPlot.Color.FromHex("69C7AD") : Color(LineBrush);
         line.LegendText = series.Name;
         if (series.RightAxis) line.Axes.YAxis = plot.Axes.Right;
      }
      if (autoscale && Series?.Count > 0) plot.Axes.AutoScale();
      _plot.Refresh();
      DrawCount++;
      OperationStartupMetrics.Mark("first-plot-drawn");
   }
}
