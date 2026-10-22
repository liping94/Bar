using System.Windows;

namespace BarChip.View.Uc;

/// <summary>只处理视口布局，不向业务 ViewModel 传递像素尺寸。</summary>
public static class OperationLayout
{
   public static readonly DependencyProperty ObserveProperty = DependencyProperty.RegisterAttached("Observe", typeof(bool),
      typeof(OperationLayout), new PropertyMetadata(false, Changed));
   public static readonly DependencyProperty IsCompactProperty = DependencyProperty.RegisterAttached("IsCompact", typeof(bool),
      typeof(OperationLayout), new PropertyMetadata(false));
   public static bool GetObserve(DependencyObject d) => (bool)d.GetValue(ObserveProperty);
   public static void SetObserve(DependencyObject d, bool value) => d.SetValue(ObserveProperty, value);
   public static bool GetIsCompact(DependencyObject d) => (bool)d.GetValue(IsCompactProperty);
   public static void SetIsCompact(DependencyObject d, bool value) => d.SetValue(IsCompactProperty, value);
   private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      if (d is not FrameworkElement element) return;
      if ((bool)e.NewValue) { element.SizeChanged += Resize; SetIsCompact(element, element.ActualWidth < 1440); }
      else element.SizeChanged -= Resize;
   }
   private static void Resize(object sender, SizeChangedEventArgs e) => SetIsCompact((DependencyObject)sender, e.NewSize.Width < 1440);
}
