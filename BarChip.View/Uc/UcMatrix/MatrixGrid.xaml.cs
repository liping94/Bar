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
      /// <summary>
      /// 初始化 MatrixGrid 实例。
      /// </summary>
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
      /// 列表数据来源。
      /// </summary>
      public IEnumerable? ItemsSource
      {
         get => (IEnumerable?)GetValue(ItemsSourceProperty);
         set => SetValue(ItemsSourceProperty, value);
      }

      /// <summary>
      /// 条目显示模板。
      /// </summary>
      public DataTemplate? ItemTemplate
      {
         get => (DataTemplate?)GetValue(ItemTemplateProperty);
         set => SetValue(ItemTemplateProperty, value);
      }

      /// <summary>
      /// 条目容器样式。
      /// </summary>
      public Style? ItemContainerStyle
      {
         get => (Style?)GetValue(ItemContainerStyleProperty);
         set => SetValue(ItemContainerStyleProperty, value);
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
}
