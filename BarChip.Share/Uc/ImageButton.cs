using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BarChip.Share.Uc;

public class ImageButton : Button
{
   /// <summary>
   /// 初始化 ImageButton 实例。
   /// </summary>
   static ImageButton()
   {
      DefaultStyleKeyProperty.OverrideMetadata(
         typeof(ImageButton),
         new FrameworkPropertyMetadata(typeof(ImageButton)));
   }



   /// <summary>
   /// 默认图片
   /// </summary>
   public ImageSource CustomImage
   {
      get => (ImageSource)GetValue(CustomImageProperty);
      set => SetValue(CustomImageProperty, value);
   }

   // Using a DependencyProperty as the backing store for CustomImage.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty CustomImageProperty =
       DependencyProperty.Register("CustomImage", typeof(ImageSource), typeof(ImageButton), new PropertyMetadata(null));

   /// <summary>
   /// 鼠标悬浮图片
   /// </summary>
   public ImageSource HoverImage
   {
      get => (ImageSource)GetValue(HoverImageProperty);
      set => SetValue(HoverImageProperty, value);
   }

   // Using a DependencyProperty as the backing store for HoverImage.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty HoverImageProperty =
       DependencyProperty.Register("HoverImage", typeof(ImageSource), typeof(ImageButton), new PropertyMetadata(null));



   /// <summary>
   /// 按钮文字信息
   /// </summary>
   public string Description
   {
      get => (string)GetValue(DescriptionProperty);
      set => SetValue(DescriptionProperty, value);
   }

   // Using a DependencyProperty as the backing store for Description.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty DescriptionProperty =
       DependencyProperty.Register("Description", typeof(string), typeof(ImageButton), new PropertyMetadata(null));



   /// <summary>
   /// 文字图片布局方式
   /// </summary>
   public Orientation Orientation
   {
      get => (Orientation)GetValue(OrientationProperty);
      set => SetValue(OrientationProperty, value);
   }

   // Using a DependencyProperty as the backing store for Orientation.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty OrientationProperty =
       DependencyProperty.Register("Orientation", typeof(Orientation), typeof(ImageButton), new PropertyMetadata(Orientation.Horizontal));


   /// <summary>
   /// 图片高度
   /// </summary>
   public double ImageHeight
   {
      get => (double)GetValue(ImageHeightProperty);
      set => SetValue(ImageHeightProperty, value);
   }

   // Using a DependencyProperty as the backing store for ImageHeight.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty ImageHeightProperty =
       DependencyProperty.Register("ImageHeight", typeof(double), typeof(ImageButton), new PropertyMetadata(20d));



   /// <summary>
   /// 图片宽度
   /// </summary>
   public double ImageWidth
   {
      get => (double)GetValue(ImageWidthProperty);
      set => SetValue(ImageWidthProperty, value);
   }

   // Using a DependencyProperty as the backing store for ImageWidth.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty ImageWidthProperty =
       DependencyProperty.Register("ImageWidth", typeof(double), typeof(ImageButton), new PropertyMetadata(20d));


   /// <summary>
   /// 图片间隔
   /// </summary>
   public Thickness ImageMargin
   {
      get => (Thickness)GetValue(ImageMarginProperty);
      set => SetValue(ImageMarginProperty, value);
   }

   // Using a DependencyProperty as the backing store for ImageMargin.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty ImageMarginProperty =
       DependencyProperty.Register("ImageMargin", typeof(Thickness), typeof(ImageButton), new PropertyMetadata(new Thickness(0)));




   /// <summary>
   /// 鼠标悬停时的画刷。
   /// </summary>
   public Brush HoverBrush
   {
      get { return (Brush)GetValue(HoverBrushProperty); }
      set { SetValue(HoverBrushProperty, value); }
   }

   // Using a DependencyProperty as the backing store for HoverBrush.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty HoverBrushProperty =
       DependencyProperty.Register("HoverBrush", typeof(Brush), typeof(ImageButton), new PropertyMetadata(null));



}
