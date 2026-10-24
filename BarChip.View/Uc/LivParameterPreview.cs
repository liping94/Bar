using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BarChip.View.Conditions;

namespace BarChip.View.Uc;

/// <summary>参数示意图，只读取当前草稿，不访问设备。</summary>
public sealed class LivParameterPreview : FrameworkElement
{
   public static readonly DependencyProperty ParametersProperty = DependencyProperty.Register(nameof(Parameters), typeof(LivCondition), typeof(LivParameterPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, Changed));
   public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(LivParameterPreview), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
   public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(nameof(TextBrush), typeof(Brush), typeof(LivParameterPreview), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
   public LivCondition? Parameters { get => (LivCondition?)GetValue(ParametersProperty); set => SetValue(ParametersProperty, value); }
   public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
   public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

   public LivParameterPreview()
   {
      SetResourceReference(LineBrushProperty, "AccentTextBrush");
      SetResourceReference(TextBrushProperty, "TextSecondaryBrush");
   }

   private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      var view = (LivParameterPreview)d;
      if (e.OldValue is LivCondition oldValue) PropertyChangedEventManager.RemoveHandler(oldValue, view.Refresh, "");
      if (e.NewValue is LivCondition newValue) PropertyChangedEventManager.AddHandler(newValue, view.Refresh, "");
   }
   private void Refresh(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

   protected override void OnRender(DrawingContext dc)
   {
      base.OnRender(dc);
      if (Parameters is not { } p || ActualWidth < 80) return;
      var half = ActualWidth / 2;
      var pen = new Pen(LineBrush, 1.5);
      void Label(string text, double x, double y) => dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
         new Typeface("Microsoft YaHei"), 11, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));
      Label($"电流扫描 · {p.StartCurrent:G5} → {p.EndCurrent:G5} mA", 0, 0);
      Label(p.IsPulse ? $"脉冲 · {p.PulseWidth:G5} / {p.PulsePeriod:G5} μs" : $"连续 · {p.ContinuousPeriod:G5} μs", half + 8, 0);
      var start = p.StartCurrent; var end = p.EndCurrent;
      if (double.IsFinite(start) && double.IsFinite(end) && end >= start && p.StepCurrent > 0)
      {
         var max = Math.Max(Math.Abs(end), 1); var x = 8d; var y = 94 - start / max * 54;
         for (var i = 1; i <= 10; i++)
         {
            var nextX = 8 + i * (half - 28) / 10; var nextY = 94 - (start + (end - start) * i / 10) / max * 54;
            dc.DrawLine(pen, new Point(x, y), new Point(nextX, y)); dc.DrawLine(pen, new Point(nextX, y), new Point(nextX, nextY));
            x = nextX; y = nextY;
         }
         Label($"步进 {p.StepCurrent:G5} mA", 0, 110);
      }
      else Label("请输入有效扫描范围", 0, 64);
      var left = half + 16; var width = half - 24;
      if (!p.IsPulse) dc.DrawLine(pen, new Point(left, 40), new Point(left + width, 40));
      else if (double.IsFinite(p.PulseWidth) && double.IsFinite(p.PulsePeriod) && p.PulseWidth > 0 && p.PulsePeriod >= p.PulseWidth)
      {
         var duty = p.PulseWidth / p.PulsePeriod;
         for (var i = 0; i < 3; i++)
         {
            var x = left + width * i / 3; var next = x + width * duty / 3; var stop = left + width * (i + 1) / 3;
            dc.DrawLine(pen, new Point(x, 94), new Point(x, 40)); dc.DrawLine(pen, new Point(x, 40), new Point(next, 40));
            dc.DrawLine(pen, new Point(next, 40), new Point(next, 94)); dc.DrawLine(pen, new Point(next, 94), new Point(stop, 94));
         }
         Label($"占空比 {duty:P0}", half + 8, 110);
      }
      else Label("请输入有效脉冲时序", half + 8, 64);
   }
}
