using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ScottPlot;
using ScottPlot.WPF;
using Colors = ScottPlot.Colors;

namespace BarChip.View.Uc;

/// <summary>
/// 良率图表的视图适配器；浮层关闭或无判定数据时不保留 ScottPlot 实例。
/// </summary>
public sealed class OperationYieldPlot : ContentControl
{
   private WpfPlot? _plot;
   private DispatcherOperation? _pending;
   /// <summary>
   /// 图表控件。
   /// </summary>
   internal WpfPlot? PlotControl => _plot;
   /// <summary>
   /// 已完成的绘制次数。
   /// </summary>
   internal int DrawCount { get; private set; }

   /// <summary>
   /// 初始化 OperationYieldPlot 实例。
   /// </summary>
   public OperationYieldPlot()
   {
      Loaded += (_, _) => Schedule();
      Unloaded += (_, _) => { _pending?.Abort(); _pending = null; Release(); };
      IsVisibleChanged += (_, _) => { if (!IsVisible) Release(); else Schedule(); };
      SizeChanged += (_, _) => Schedule();
   }

   public static readonly DependencyProperty OkCountProperty = DependencyProperty.Register(nameof(OkCount), typeof(int), typeof(OperationYieldPlot), new PropertyMetadata(0, Changed));
   public static readonly DependencyProperty NgCountProperty = DependencyProperty.Register(nameof(NgCount), typeof(int), typeof(OperationYieldPlot), new PropertyMetadata(0, Changed));
   public static readonly DependencyProperty DisplayModeProperty = DependencyProperty.Register(nameof(DisplayMode), typeof(string), typeof(OperationYieldPlot), new PropertyMetadata("环形图", Changed));
   public static readonly DependencyProperty AxisBrushProperty = DependencyProperty.Register(nameof(AxisBrush), typeof(Brush), typeof(OperationYieldPlot), new PropertyMetadata(Brushes.Gray, Changed));
   public static readonly DependencyProperty OkBrushProperty = DependencyProperty.Register(nameof(OkBrush), typeof(Brush), typeof(OperationYieldPlot), new PropertyMetadata(Brushes.SeaGreen, Changed));
   public static readonly DependencyProperty NgBrushProperty = DependencyProperty.Register(nameof(NgBrush), typeof(Brush), typeof(OperationYieldPlot), new PropertyMetadata(Brushes.IndianRed, Changed));
   /// <summary>
   /// 合格数量。
   /// </summary>
   public int OkCount { get => (int)GetValue(OkCountProperty); set => SetValue(OkCountProperty, value); }
   /// <summary>
   /// 不合格数量。
   /// </summary>
   public int NgCount { get => (int)GetValue(NgCountProperty); set => SetValue(NgCountProperty, value); }
   /// <summary>
   /// 显示模式。
   /// </summary>
   public string DisplayMode { get => (string)GetValue(DisplayModeProperty); set => SetValue(DisplayModeProperty, value); }
   /// <summary>
   /// 坐标轴画刷。
   /// </summary>
   public Brush AxisBrush { get => (Brush)GetValue(AxisBrushProperty); set => SetValue(AxisBrushProperty, value); }
   /// <summary>
   /// 合格状态画刷。
   /// </summary>
   public Brush OkBrush { get => (Brush)GetValue(OkBrushProperty); set => SetValue(OkBrushProperty, value); }
   /// <summary>
   /// 不合格状态画刷。
   /// </summary>
   public Brush NgBrush { get => (Brush)GetValue(NgBrushProperty); set => SetValue(NgBrushProperty, value); }
   /// <summary>
   /// 在配置变化后同步关联状态。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((OperationYieldPlot)d).Schedule();
   /// <summary>
   /// 将配置颜色转换为绘图库使用的颜色值。
   /// </summary>
   /// <param name="brush">绘制使用的画刷。</param>
   /// <returns>绘图库使用的颜色值。</returns>
   private static ScottPlot.Color Color(Brush brush) => brush is SolidColorBrush b
      ? new ScottPlot.Color(b.Color.R, b.Color.G, b.Color.B, b.Color.A) : Colors.Transparent;

   /// <summary>
   /// 合并刷新请求并安排下一次图表绘制。
   /// </summary>
   private void Schedule()
   {
      if (!IsLoaded || _pending is { Status: DispatcherOperationStatus.Pending }) return;
      _pending = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
      {
         _pending = null;
         if (!IsVisible || OkCount + NgCount <= 0 || ActualWidth <= 0 || ActualHeight <= 0) { Release(); return; }
         if (_plot is null) { _plot = new WpfPlot { Background = Brushes.Transparent, IsHitTestVisible = false }; Content = _plot; }
         Draw();
      }));
   }
   /// <summary>
   /// 释放当前持有的资源或设备使用权。
   /// </summary>
   private void Release()
   {
      if (_plot is null) return;
      _plot.Plot.Clear(); Content = null;
      _plot.Plot.Dispose(); _plot = null;
   }
   /// <summary>
   /// 绘制当前范围内的良率统计图。
   /// </summary>
   private void Draw()
   {
      var plot = _plot!.Plot;
      plot.Clear(); plot.HideLegend();
      // 环形图添加等比例坐标规则；切换到柱状图前清理，避免柱间距被压缩。
      plot.Axes.Rules.Clear();
      plot.FigureBackground.Color = plot.DataBackground.Color = Colors.Transparent;
      plot.Axes.Color(Color(AxisBrush));
      if (DisplayMode == "柱状图")
      {
         plot.Axes.Frameless(false);
         plot.Layout.Default();
         plot.Grid.IsVisible = true;
         plot.Grid.MajorLineColor = Color(AxisBrush).WithAlpha(.12);
         var bars = plot.Add.Bars(new Bar[]
         {
            new() { Position = 0, Value = OkCount, FillColor = Color(OkBrush), LineWidth = 0, Size = .55, Label = OkCount.ToString() },
            new() { Position = 1, Value = NgCount, FillColor = Color(NgBrush), LineWidth = 0, Size = .55, Label = NgCount.ToString() }
         });
         bars.ValueLabelStyle.ForeColor = Color(AxisBrush);
         bars.ValueLabelStyle.FontSize = 14;
         plot.Axes.Bottom.SetTicks(new double[] { 0, 1 }, new[] { "OK", "NG" });
         plot.Axes.SetLimits(-.7, 1.7, 0, Math.Max(OkCount, NgCount) * 1.25);
      }
      else
      {
         plot.Axes.Frameless(); plot.Grid.IsVisible = false; plot.Layout.Frameless();
         var pie = plot.Add.Pie(new PieSlice[]
         {
            new() { Value = OkCount, FillColor = Color(OkBrush) },
            new() { Value = NgCount, FillColor = Color(NgBrush) }
         }.Where(s => s.Value > 0).ToArray());
         pie.DonutFraction = .72; pie.LineWidth = 0; pie.Padding = .05;
      }
      _plot.Refresh(); DrawCount++;
   }
}
