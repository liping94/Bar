using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc.UcMatrix;

public sealed class MatrixPanel : Panel
{
   public static readonly DependencyProperty RowCountProperty =
       DependencyProperty.Register(
           nameof(RowCount),
           typeof(int),
           typeof(MatrixPanel),
           new FrameworkPropertyMetadata(
               1,
               FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange,
               null,
               CoercePositiveInteger));

   public static readonly DependencyProperty ColumnCountProperty =
       DependencyProperty.Register(
           nameof(ColumnCount),
           typeof(int),
           typeof(MatrixPanel),
           new FrameworkPropertyMetadata(
               1,
               FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange,
               null,
               CoercePositiveInteger));

   public static readonly DependencyProperty ArrangeDirectionProperty =
       DependencyProperty.Register(
           nameof(ArrangeDirection),
           typeof(MatrixArrangeDirection),
           typeof(MatrixPanel),
           new FrameworkPropertyMetadata(MatrixArrangeDirection.RowFirst, FrameworkPropertyMetadataOptions.AffectsArrange));

   public static readonly DependencyProperty StartCornerProperty =
       DependencyProperty.Register(
           nameof(StartCorner),
           typeof(MatrixStartCorner),
           typeof(MatrixPanel),
           new FrameworkPropertyMetadata(MatrixStartCorner.TopLeft, FrameworkPropertyMetadataOptions.AffectsArrange));

   public static readonly DependencyProperty FillCountProperty =
       DependencyProperty.Register(
           nameof(FillCount),
           typeof(int?),
           typeof(MatrixPanel),
           new FrameworkPropertyMetadata(
               null,
               FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange,
               null,
               CoerceNullableNonNegativeInteger));

   public static readonly DependencyProperty ItemSpacingProperty =
       DependencyProperty.Register(
           nameof(ItemSpacing),
           typeof(double),
           typeof(MatrixPanel),
           new FrameworkPropertyMetadata(
               8d,
               FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange,
               null,
               CoerceNonNegativeDouble));

   /// <summary>
   /// 当前行数量。
   /// </summary>
   public int RowCount
   {
      get => (int)GetValue(RowCountProperty);
      set => SetValue(RowCountProperty, value);
   }

   /// <summary>
   /// 当前列数量。
   /// </summary>
   public int ColumnCount
   {
      get => (int)GetValue(ColumnCountProperty);
      set => SetValue(ColumnCountProperty, value);
   }

   /// <summary>
   /// 矩阵排列方向。
   /// </summary>
   public MatrixArrangeDirection ArrangeDirection
   {
      get => (MatrixArrangeDirection)GetValue(ArrangeDirectionProperty);
      set => SetValue(ArrangeDirectionProperty, value);
   }

   /// <summary>
   /// 矩阵编号起始角。
   /// </summary>
   public MatrixStartCorner StartCorner
   {
      get => (MatrixStartCorner)GetValue(StartCornerProperty);
      set => SetValue(StartCornerProperty, value);
   }

   /// <summary>
   /// 已填充位置数量。
   /// </summary>
   public int? FillCount
   {
      get => (int?)GetValue(FillCountProperty);
      set => SetValue(FillCountProperty, value);
   }

   /// <summary>
   /// 条目间距。
   /// </summary>
   public double ItemSpacing
   {
      get => (double)GetValue(ItemSpacingProperty);
      set => SetValue(ItemSpacingProperty, value);
   }

   /// <summary>
   /// 测量子元素并计算控件所需尺寸。
   /// </summary>
   /// <param name="availableSize">布局可用尺寸。</param>
   /// <returns>根据子元素布局计算的控件尺寸。</returns>
   protected override Size MeasureOverride(Size availableSize)
   {
      var rows = RowCount;
      var columns = ColumnCount;
      var horizontalSpacing = GetHorizontalSpacing(availableSize.Width, columns);
      var spacingX = horizontalSpacing * Math.Max(0, columns - 1);
      var spacingY = GetTotalSpacing(rows);
      var hasFiniteWidth = IsFinite(availableSize.Width);
      var hasFiniteHeight = IsFinite(availableSize.Height);

      var cellWidth = hasFiniteWidth
          ? Math.Max(0, (availableSize.Width - spacingX) / columns)
          : double.PositiveInfinity;

      var cellHeight = hasFiniteHeight
          ? Math.Max(0, (availableSize.Height - spacingY) / rows)
          : double.PositiveInfinity;

      var maxDesiredWidth = 0d;
      var maxDesiredHeight = 0d;
      var capacity = GetEffectiveCapacity(rows, columns);

      for (var index = 0; index < InternalChildren.Count; index++)
      {
         var child = InternalChildren[index];
         var measureSize = index < capacity ? new Size(cellWidth, cellHeight) : new Size(0, 0);

         child.Measure(measureSize);
         maxDesiredWidth = Math.Max(maxDesiredWidth, child.DesiredSize.Width);
         maxDesiredHeight = Math.Max(maxDesiredHeight, child.DesiredSize.Height);
      }

      var desiredWidth = hasFiniteWidth ? availableSize.Width : (maxDesiredWidth * columns) + spacingX;
      var desiredHeight = hasFiniteHeight ? availableSize.Height : (maxDesiredHeight * rows) + spacingY;

      return new Size(desiredWidth, desiredHeight);
   }

   /// <summary>
   /// 根据最终尺寸排列子元素。
   /// </summary>
   /// <param name="finalSize">控件最终可用尺寸。</param>
   /// <returns>根据子元素布局计算的控件尺寸。</returns>
   protected override Size ArrangeOverride(Size finalSize)
   {
      var rows = RowCount;
      var columns = ColumnCount;
      var horizontalSpacing = GetHorizontalSpacing(finalSize.Width, columns);
      var spacingX = horizontalSpacing * Math.Max(0, columns - 1);
      var spacingY = GetTotalSpacing(rows);
      var cellWidth = Math.Max(0, (finalSize.Width - spacingX) / columns);
      var cellHeight = Math.Max(0, (finalSize.Height - spacingY) / rows);
      var capacity = GetEffectiveCapacity(rows, columns);

      for (var index = 0; index < InternalChildren.Count; index++)
      {
         var child = InternalChildren[index];

         if (index >= capacity)
         {
            child.Arrange(new Rect(0, 0, 0, 0));
            continue;
         }

         var (row, column) = GetCellPosition(index, rows, columns);
         var x = column * (cellWidth + horizontalSpacing);
         var y = row * (cellHeight + ItemSpacing);
         child.Arrange(new Rect(x, y, cellWidth, cellHeight));
      }

      return finalSize;
   }

   /// <summary>
   /// 获取矩阵实际容量。
   /// </summary>
   /// <param name="rows">行集合。</param>
   /// <param name="columns">列集合。</param>
   /// <returns>矩阵当前可以容纳的条目数。</returns>
   private int GetEffectiveCapacity(int rows, int columns)
   {
      var totalCapacity = rows * columns;
      return FillCount.HasValue
          ? Math.Clamp(FillCount.Value, 0, totalCapacity)
          : totalCapacity;
   }

   /// <summary>列数多时先收紧横向间距，始终为每个单元保留实际宽度，测量与排列使用同一规则。</summary>
   private double GetHorizontalSpacing(double width, int columns)
      => IsFinite(width) ? Math.Min(ItemSpacing, width / (columns * 4d)) : ItemSpacing;

   /// <summary>
   /// 获取矩阵单元格位置。
   /// </summary>
   /// <param name="index">从零开始的索引。</param>
   /// <param name="rows">行集合。</param>
   /// <param name="columns">列集合。</param>
   /// <returns>单元格对应的行号和列号。</returns>
   private (int Row, int Column) GetCellPosition(int index, int rows, int columns)
   {
      var (row, column) = ArrangeDirection == MatrixArrangeDirection.RowFirst
          ? (index / columns, index % columns)
          : (index % rows, index / rows);

      return StartCorner switch
      {
         MatrixStartCorner.TopLeft => (row, column),
         MatrixStartCorner.TopRight => (row, columns - 1 - column),
         MatrixStartCorner.BottomLeft => (rows - 1 - row, column),
         MatrixStartCorner.BottomRight => (rows - 1 - row, columns - 1 - column),
         _ => (row, column)
      };
   }

   /// <summary>
   /// 获取矩阵间距总和。
   /// </summary>
   /// <param name="slotCount">料盒槽位数量。</param>
   /// <returns>矩阵在该方向上占用的总间距。</returns>
   private double GetTotalSpacing(int slotCount)
   {
      return Math.Max(0, slotCount - 1) * ItemSpacing;
   }

   /// <summary>
   /// 判断数值是否为有限值。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <returns>数值是否为有限值的判断结果。</returns>
   private static bool IsFinite(double value)
   {
      return !double.IsNaN(value) && !double.IsInfinity(value);
   }

   /// <summary>
   /// 将属性值限制为正整数。
   /// </summary>
   /// <param name="dependencyObject">目标依赖对象。</param>
   /// <param name="value">待处理的值。</param>
   /// <returns>约束后的正整数。</returns>
   private static object CoercePositiveInteger(DependencyObject dependencyObject, object value)
   {
      return value is int number ? Math.Max(1, number) : 1;
   }

   /// <summary>
   /// 将属性值限制为非负有限数值。
   /// </summary>
   /// <param name="dependencyObject">目标依赖对象。</param>
   /// <param name="value">待处理的值。</param>
   /// <returns>约束后的非负有限数值。</returns>
   private static object CoerceNonNegativeDouble(DependencyObject dependencyObject, object value)
   {
      return value is double number && !double.IsNaN(number) && !double.IsInfinity(number)
          ? Math.Max(0, number)
          : 0d;
   }

   /// <summary>
   /// 将可空整数属性限制为非负值。
   /// </summary>
   /// <param name="dependencyObject">目标依赖对象。</param>
   /// <param name="value">待处理的值。</param>
   /// <returns>约束后的非负整数或 null。</returns>
   private static object? CoerceNullableNonNegativeInteger(DependencyObject dependencyObject, object? value)
   {
      return value is int number ? Math.Max(0, number) : null;
   }
}
