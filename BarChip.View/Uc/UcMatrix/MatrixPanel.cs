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

   public int RowCount
   {
      get => (int)GetValue(RowCountProperty);
      set => SetValue(RowCountProperty, value);
   }

   public int ColumnCount
   {
      get => (int)GetValue(ColumnCountProperty);
      set => SetValue(ColumnCountProperty, value);
   }

   public MatrixArrangeDirection ArrangeDirection
   {
      get => (MatrixArrangeDirection)GetValue(ArrangeDirectionProperty);
      set => SetValue(ArrangeDirectionProperty, value);
   }

   public MatrixStartCorner StartCorner
   {
      get => (MatrixStartCorner)GetValue(StartCornerProperty);
      set => SetValue(StartCornerProperty, value);
   }

   public int? FillCount
   {
      get => (int?)GetValue(FillCountProperty);
      set => SetValue(FillCountProperty, value);
   }

   public double ItemSpacing
   {
      get => (double)GetValue(ItemSpacingProperty);
      set => SetValue(ItemSpacingProperty, value);
   }

   protected override Size MeasureOverride(Size availableSize)
   {
      var rows = RowCount;
      var columns = ColumnCount;
      var spacingX = GetTotalSpacing(columns);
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

   protected override Size ArrangeOverride(Size finalSize)
   {
      var rows = RowCount;
      var columns = ColumnCount;
      var spacingX = GetTotalSpacing(columns);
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
         var x = column * (cellWidth + ItemSpacing);
         var y = row * (cellHeight + ItemSpacing);
         child.Arrange(new Rect(x, y, cellWidth, cellHeight));
      }

      return finalSize;
   }

   private int GetEffectiveCapacity(int rows, int columns)
   {
      var totalCapacity = rows * columns;
      return FillCount.HasValue
          ? Math.Clamp(FillCount.Value, 0, totalCapacity)
          : totalCapacity;
   }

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

   private double GetTotalSpacing(int slotCount)
   {
      return Math.Max(0, slotCount - 1) * ItemSpacing;
   }

   private static bool IsFinite(double value)
   {
      return !double.IsNaN(value) && !double.IsInfinity(value);
   }

   private static object CoercePositiveInteger(DependencyObject dependencyObject, object value)
   {
      return value is int number ? Math.Max(1, number) : 1;
   }

   private static object CoerceNonNegativeDouble(DependencyObject dependencyObject, object value)
   {
      return value is double number && !double.IsNaN(number) && !double.IsInfinity(number)
          ? Math.Max(0, number)
          : 0d;
   }

   private static object? CoerceNullableNonNegativeInteger(DependencyObject dependencyObject, object? value)
   {
      return value is int number ? Math.Max(0, number) : null;
   }
}