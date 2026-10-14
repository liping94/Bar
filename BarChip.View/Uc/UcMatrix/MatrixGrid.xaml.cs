using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc.UcMatrix
{
   /// <summary>
   /// MatrixGrid.xaml 的交互逻辑
   /// </summary>
   public partial class MatrixGrid
   {
      public MatrixGrid()
      {
         InitializeComponent();
      }

      public static readonly DependencyProperty RowCountProperty =
       DependencyProperty.Register(
           nameof(RowCount),
           typeof(int),
           typeof(MatrixGrid),
           new FrameworkPropertyMetadata(
               1,
               FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
               null,
               CoercePositiveInteger));

      public static readonly DependencyProperty ColumnCountProperty =
          DependencyProperty.Register(
              nameof(ColumnCount),
              typeof(int),
              typeof(MatrixGrid),
              new FrameworkPropertyMetadata(
                  1,
                  FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                  null,
                  CoercePositiveInteger));

      public static readonly DependencyProperty ArrangeDirectionProperty =
          DependencyProperty.Register(
              nameof(ArrangeDirection),
              typeof(MatrixArrangeDirection),
              typeof(MatrixGrid),
              new FrameworkPropertyMetadata(MatrixArrangeDirection.RowFirst, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

      public static readonly DependencyProperty StartCornerProperty =
          DependencyProperty.Register(
              nameof(StartCorner),
              typeof(MatrixStartCorner),
              typeof(MatrixGrid),
              new FrameworkPropertyMetadata(MatrixStartCorner.TopLeft, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

      public static readonly DependencyProperty FillCountProperty =
          DependencyProperty.Register(
              nameof(FillCount),
              typeof(int?),
              typeof(MatrixGrid),
              new FrameworkPropertyMetadata(
                  null,
                  FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                  null,
                  CoerceNullableNonNegativeInteger));

      public static readonly DependencyProperty ItemSpacingProperty =
          DependencyProperty.Register(
              nameof(ItemSpacing),
              typeof(double),
              typeof(MatrixGrid),
              new PropertyMetadata(8d, null, CoerceNonNegativeDouble));

      public static readonly DependencyProperty ItemsSourceProperty =
          DependencyProperty.Register(
              nameof(ItemsSource),
              typeof(IEnumerable),
              typeof(MatrixGrid),
              new PropertyMetadata(null));

      public static readonly DependencyProperty ItemTemplateProperty =
          DependencyProperty.Register(
              nameof(ItemTemplate),
              typeof(DataTemplate),
              typeof(MatrixGrid),
              new PropertyMetadata(null));

      public static readonly DependencyProperty ItemContainerStyleProperty =
          DependencyProperty.Register(
              nameof(ItemContainerStyle),
              typeof(Style),
              typeof(MatrixGrid),
              new PropertyMetadata(null));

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

      public IEnumerable? ItemsSource
      {
         get => (IEnumerable?)GetValue(ItemsSourceProperty);
         set => SetValue(ItemsSourceProperty, value);
      }

      public DataTemplate? ItemTemplate
      {
         get => (DataTemplate?)GetValue(ItemTemplateProperty);
         set => SetValue(ItemTemplateProperty, value);
      }

      public Style? ItemContainerStyle
      {
         get => (Style?)GetValue(ItemContainerStyleProperty);
         set => SetValue(ItemContainerStyleProperty, value);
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
}
