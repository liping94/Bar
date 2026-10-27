using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BarChip.Share.Uc;

public class CustomExpander : Expander
{
   /// <summary>
   /// 初始化 CustomExpander 实例。
   /// </summary>
   static CustomExpander()
   {
      DefaultStyleKeyProperty.OverrideMetadata(typeof(CustomExpander), new FrameworkPropertyMetadata(typeof(CustomExpander)));
   }
   /// <summary>
   /// 标题前景色
   /// </summary>
   public Brush HeaderForeBrush
   {
      get => (Brush)GetValue(HeaderForeBrushProperty);
      set => SetValue(HeaderForeBrushProperty, value);
   }

   // Using a DependencyProperty as the backing store for HeaderForeBrush.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty HeaderForeBrushProperty =
       DependencyProperty.Register("HeaderForeBrush", typeof(Brush), typeof(CustomExpander), new PropertyMetadata(null));
}
