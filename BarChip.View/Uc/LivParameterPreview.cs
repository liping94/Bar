using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using BarChip.View.Conditions;
using BarChip.Common.Models.Conditions;

namespace BarChip.View.Uc;

/// <summary>
/// 参数示意图，只读取当前草稿，不访问设备。
/// </summary>
public sealed class LivParameterPreview : FrameworkElement
{
   public static readonly DependencyProperty ParametersProperty = DependencyProperty.Register(nameof(Parameters), typeof(LivCondition), typeof(LivParameterPreview), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, Changed));
   public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(LivParameterPreview), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
   public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(nameof(TextBrush), typeof(Brush), typeof(LivParameterPreview), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
   /// <summary>
   /// 配置参数。
   /// </summary>
   public LivCondition? Parameters { get => (LivCondition?)GetValue(ParametersProperty); set => SetValue(ParametersProperty, value); }
   /// <summary>
   /// 线条画刷。
   /// </summary>
   public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
   /// <summary>
   /// 文本内容画刷。
   /// </summary>
   public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

   /// <summary>
   /// 初始化 LivParameterPreview 实例。
   /// </summary>
   public LivParameterPreview()
   {
      SetResourceReference(LineBrushProperty, "AccentTextBrush");
      SetResourceReference(TextBrushProperty, "TextSecondaryBrush");
      WeakEventManager<Language.LangService, EventArgs>.AddHandler(
         BarChip.Language.LangService.Instance, nameof(BarChip.Language.LangService.LanguageChanged), LanguageChanged);
   }

   private void LanguageChanged(object? sender, EventArgs e) => InvalidateVisual();

   /// <summary>
   /// 在配置变化后同步关联状态。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      var view = (LivParameterPreview)d;
      if (e.OldValue is LivCondition oldValue) PropertyChangedEventManager.RemoveHandler(oldValue, view.Refresh, "");
      if (e.NewValue is LivCondition newValue) PropertyChangedEventManager.AddHandler(newValue, view.Refresh, "");
   }
   /// <summary>
   /// 刷新界面或缓存中的当前状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void Refresh(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

   /// <summary>
   /// 绘制当前控件内容。
   /// </summary>
   /// <param name="dc">绘图上下文。</param>
   protected override void OnRender(DrawingContext dc)
   {
      base.OnRender(dc);
      if (Parameters is not { } p || ActualWidth < 80) return;
      var half = ActualWidth / 2;
      var pen = new Pen(LineBrush, 1.5);
      // 每段文字限定在所属半区内，英文或大数值不会覆盖旁边的示意图。
      void Label(string text, double x, double y) => dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
         new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
         11, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
         { MaxTextWidth = Math.Max(1, half - 16), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis }, new Point(x, y));
      Label(BarChip.Language.LangService.Instance.Format("UiCurrentScan0G51G5MA", p.StartCurrent, p.EndCurrent), 0, 0);
      Label(p.IsPulse ? BarChip.Language.LangService.Instance.Format("UiPulse0G51G5S", p.PulseWidth, p.PulsePeriod) : BarChip.Language.LangService.Instance.Format("UiContinuous0G5S", p.ContinuousPeriod), half + 8, 0);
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
         Label(BarChip.Language.LangService.Instance.Format("UiStep0G5MA", p.StepCurrent), 0, 110);
      }
      else Label(BarChip.Language.LangService.Instance.GetValue("UiEnterAValidScanRange"), 0, 64);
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
         Label(BarChip.Language.LangService.Instance.Format("UiDutyCycle0P0", duty), half + 8, 110);
      }
      else Label(BarChip.Language.LangService.Instance.GetValue("UiEnterValidPulseTiming"), half + 8, 64);
   }
}
