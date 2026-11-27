using System.Windows;

namespace BarChip.View.Uc;

/// <summary>
/// 只处理视口布局，不向业务 ViewModel 传递像素尺寸。
/// </summary>
public static class OperationLayout
{
   public static readonly DependencyProperty StationPanelHeightProperty = DependencyProperty.RegisterAttached(
      "StationPanelHeight", typeof(double), typeof(OperationLayout),
      new FrameworkPropertyMetadata(620d, FrameworkPropertyMetadataOptions.Inherits));
   public static double GetStationPanelHeight(DependencyObject d) => (double)d.GetValue(StationPanelHeightProperty);
   public static void SetStationPanelHeight(DependencyObject d, double value) => d.SetValue(StationPanelHeightProperty, value);
   public static readonly DependencyProperty ChartPlotHeightProperty = DependencyProperty.RegisterAttached(
      "ChartPlotHeight", typeof(double), typeof(OperationLayout),
      new FrameworkPropertyMetadata(280d, FrameworkPropertyMetadataOptions.Inherits));
   public static double GetChartPlotHeight(DependencyObject d) => (double)d.GetValue(ChartPlotHeightProperty);
   public static void SetChartPlotHeight(DependencyObject d, double value) => d.SetValue(ChartPlotHeightProperty, value);
   public static readonly DependencyProperty HasChartLaneSelectorProperty = DependencyProperty.RegisterAttached(
      "HasChartLaneSelector", typeof(bool), typeof(OperationLayout),
      new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
   public static bool GetHasChartLaneSelector(DependencyObject d) => (bool)d.GetValue(HasChartLaneSelectorProperty);
   public static void SetHasChartLaneSelector(DependencyObject d, bool value) => d.SetValue(HasChartLaneSelectorProperty, value);
   public static readonly DependencyProperty StationChartItemSizeProperty = DependencyProperty.RegisterAttached(
      "StationChartItemSize", typeof(Size), typeof(OperationLayout),
      new FrameworkPropertyMetadata(Size.Empty, FrameworkPropertyMetadataOptions.Inherits));
   /// <summary>展开工位前的图表块尺寸，只在视图层保存，供展开后按原尺寸换行。</summary>
   public static Size GetStationChartItemSize(DependencyObject d) => (Size)d.GetValue(StationChartItemSizeProperty);
   public static void SetStationChartItemSize(DependencyObject d, Size value) => d.SetValue(StationChartItemSizeProperty, value);
   public static readonly DependencyProperty ObserveProperty = DependencyProperty.RegisterAttached("Observe", typeof(bool),
      typeof(OperationLayout), new PropertyMetadata(false, Changed));
   public static readonly DependencyProperty IsCompactProperty = DependencyProperty.RegisterAttached("IsCompact", typeof(bool),
      // Shared styles, including row/column definitions, read this inherited state directly.
      typeof(OperationLayout), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
   /// <summary>
   /// 获取是否启用尺寸观察。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <returns>是否启用尺寸观察。</returns>
   public static bool GetObserve(DependencyObject d) => (bool)d.GetValue(ObserveProperty);
   /// <summary>
   /// 设置是否启用尺寸观察。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="value">待处理的值。</param>
   public static void SetObserve(DependencyObject d, bool value) => d.SetValue(ObserveProperty, value);
   /// <summary>
   /// 获取是否使用紧凑布局。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <returns>是否使用紧凑布局。</returns>
   public static bool GetIsCompact(DependencyObject d) => (bool)d.GetValue(IsCompactProperty);
   /// <summary>
   /// 设置是否使用紧凑布局。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="value">待处理的值。</param>
   public static void SetIsCompact(DependencyObject d, bool value) => d.SetValue(IsCompactProperty, value);
   /// <summary>
   /// 在配置变化后同步关联状态。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      if (d is not FrameworkElement element) return;
      if ((bool)e.NewValue) { element.SizeChanged += Resize; SetIsCompact(element, element.ActualWidth < 1440); }
      else element.SizeChanged -= Resize;
   }
   /// <summary>
   /// 根据可用宽度更新紧凑布局状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Resize(object sender, SizeChangedEventArgs e) => SetIsCompact((DependencyObject)sender, e.NewSize.Width < 1440);
}
