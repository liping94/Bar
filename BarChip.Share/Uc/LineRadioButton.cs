using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BarChip.Share.Uc;


public class LineRadioButton : RadioButton
{
   /// <summary>
   /// 初始化 LineRadioButton 实例。
   /// </summary>
   static LineRadioButton()
   {
      DefaultStyleKeyProperty.OverrideMetadata(
         typeof(LineRadioButton),
         new FrameworkPropertyMetadata(typeof(LineRadioButton)));
   }



   /// <summary>
   /// 标题。
   /// </summary>
   public string Title
   {
      get => (string)GetValue(TitleProperty);
      set => SetValue(TitleProperty, value);
   }

   // Using a DependencyProperty as the backing store for Title.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty TitleProperty =
      DependencyProperty.Register("Title", typeof(string), typeof(LineRadioButton), new PropertyMetadata(null));




   /// <summary>
   /// · 选中填充色
   /// </summary>
   public Brush FillBrush
   {
      get => (Brush)GetValue(FillBrushProperty);
      set => SetValue(FillBrushProperty, value);
   }

   // Using a DependencyProperty as the backing store for FillBrush.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty FillBrushProperty =
      DependencyProperty.Register("FillBrush", typeof(Brush), typeof(LineRadioButton), new PropertyMetadata(null));



}
