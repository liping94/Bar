using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc;

/// <summary>
/// 总览按实际视口均分图高；展开工位后按原尺寸从左到右排列，空间不足时换行。
/// </summary>
public sealed class OperationChartPanel : Panel
{
   private const double MinimumPlotHeight = 220;
   private double _rowHeight;

   public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
      nameof(Columns), typeof(int), typeof(OperationChartPanel),
      new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsMeasure));

   public static readonly DependencyProperty ViewportHeightProperty = DependencyProperty.Register(
      nameof(ViewportHeight), typeof(double), typeof(OperationChartPanel),
      new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

   public static readonly DependencyProperty ReferenceItemSizeProperty = DependencyProperty.Register(
      nameof(ReferenceItemSize), typeof(Size), typeof(OperationChartPanel),
      new FrameworkPropertyMetadata(Size.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure));
   public static readonly DependencyProperty MinimumItemHeightProperty = DependencyProperty.Register(
      nameof(MinimumItemHeight), typeof(double), typeof(OperationChartPanel),
      new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

   /// <summary>总览中的实际图表块尺寸，包含容器边距，供工位展开时复用。</summary>
   public Size MeasuredItemSize { get; private set; } = Size.Empty;

   /// <summary>为空时自适应视口；有值时按指定的原始尺寸排列。</summary>
   public Size ReferenceItemSize
   {
      get => (Size)GetValue(ReferenceItemSizeProperty);
      set => SetValue(ReferenceItemSizeProperty, value);
   }

   /// <summary>页面指定的图表列数上限，实际列数不超过图表数量。</summary>
   public int Columns
   {
      get => (int)GetValue(ColumnsProperty);
      set => SetValue(ColumnsProperty, value);
   }

   /// <summary>外层 ScrollViewer 的实际视口高度（DIP），已经扣除工位标题和卡片内边距。</summary>
   public double ViewportHeight
   {
      get => (double)GetValue(ViewportHeightProperty);
      set => SetValue(ViewportHeightProperty, value);
   }

   /// <summary>总览工位使用同一行高下限，选择条显隐时同排图表仍能对齐。</summary>
   public double MinimumItemHeight
   {
      get => (double)GetValue(MinimumItemHeightProperty);
      set => SetValue(MinimumItemHeightProperty, value);
   }

   protected override Size MeasureOverride(Size availableSize)
   {
      var children = VisibleChildren();
      if (children.Length == 0)
      {
         MeasuredItemSize = Size.Empty;
         return new Size();
      }

      var keepsOriginalSize = HasReferenceItemSize;
      // 展开时由原始宽度决定能放几张，不按剩余图数重新拉伸。
      var columns = GetColumns(availableSize.Width, children.Length);
      var cellWidth = keepsOriginalSize ? Math.Min(availableSize.Width, ReferenceItemSize.Width) : availableSize.Width / columns;
      var largestOverhead = 0d;
      var overheads = new double[children.Length];
      var desiredWidth = 0d;
      for (var index = 0; index < children.Length; index++)
      {
         // 先按当前绘图区高度测量，差值包含卡片边距和可见选择条。
         var child = children[index];
         child.Measure(new Size(cellWidth, double.PositiveInfinity));
         overheads[index] = Math.Max(0, child.DesiredSize.Height - OperationLayout.GetChartPlotHeight(child));
         largestOverhead = Math.Max(largestOverhead, overheads[index]);
         desiredWidth = Math.Max(desiredWidth, child.DesiredSize.Width);
      }

      var rows = (children.Length + columns - 1) / columns;
      var viewport = double.IsFinite(ViewportHeight) ? Math.Max(0, ViewportHeight) : 0;
      var minimumRowHeight = Math.Max(MinimumItemHeight, MinimumPlotHeight + largestOverhead);
      var visibleRows = Math.Min(rows, 2);
      // 两行空间不足时保持最小高度并滚动，避免在临界尺寸突然从两行跳成一张大图。
      // 向下取整留出不足一行的舍入余量，避免恰好容纳时出现多余的纵向滚动条。
      _rowHeight = Math.Max(minimumRowHeight,
         keepsOriginalSize ? ReferenceItemSize.Height : Math.Floor(viewport / visibleRows));
      for (var index = 0; index < children.Length; index++)
      {
         // 各图扣除各自的选择条高度，让有无选择条的图表块都铺满对应行。
         var child = children[index];
         OperationLayout.SetChartPlotHeight(child, _rowHeight - overheads[index]);
         child.Measure(new Size(cellWidth, _rowHeight));
      }

      MeasuredItemSize = new Size(double.IsFinite(cellWidth) ? cellWidth : desiredWidth, _rowHeight);

      return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : desiredWidth * columns,
         rows * _rowHeight);
   }

   protected override Size ArrangeOverride(Size finalSize)
   {
      var children = VisibleChildren();
      var columns = GetColumns(finalSize.Width, children.Length);
      var cellWidth = HasReferenceItemSize ? Math.Min(finalSize.Width, ReferenceItemSize.Width) : finalSize.Width / columns;
      for (var index = 0; index < children.Length; index++)
         children[index].Arrange(new Rect(index % columns * cellWidth, index / columns * _rowHeight,
            cellWidth, _rowHeight));
      return finalSize;
   }

   private bool HasReferenceItemSize => !ReferenceItemSize.IsEmpty
      && double.IsFinite(ReferenceItemSize.Width) && ReferenceItemSize.Width > 0
      && double.IsFinite(ReferenceItemSize.Height) && ReferenceItemSize.Height > 0;

   private UIElement[] VisibleChildren() =>
      InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed).ToArray();

   private int GetColumns(double width, int itemCount)
   {
      var count = Math.Max(1, itemCount);
      if (!HasReferenceItemSize) return Math.Clamp(Columns, 1, count);
      if (!double.IsFinite(width)) return count;
      return (int)Math.Clamp(Math.Floor(width / ReferenceItemSize.Width), 1, count);
   }
}
