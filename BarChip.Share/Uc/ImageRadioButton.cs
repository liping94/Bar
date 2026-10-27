using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BarChip.Share.Uc;

public class ImageRadioButton : RadioButton
{
   /// <summary>
   /// 初始化 ImageRadioButton 实例。
   /// </summary>
   static ImageRadioButton()
   {
      DefaultStyleKeyProperty.OverrideMetadata(typeof(ImageRadioButton),new FrameworkPropertyMetadata(typeof(ImageRadioButton)));
   }

   /// <summary>
   /// 描述
   /// </summary>
   public string Description
   {
      get => (string)GetValue(DescriptionProperty);
      set => SetValue(DescriptionProperty, value);
   }

   // Using a DependencyProperty as the backing store for Description.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty DescriptionProperty =
       DependencyProperty.Register("Description", typeof(string), typeof(ImageRadioButton), new PropertyMetadata(null));
   /// <summary>
   /// 默认图片资源
   /// </summary>
   public ImageSource CustomImage
   {
      get => (ImageSource)GetValue(CustomImageProperty);
      set => SetValue(CustomImageProperty, value);
   }

   // Using a DependencyProperty as the backing store for CustomImage.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty CustomImageProperty =
       DependencyProperty.Register("CustomImage", typeof(ImageSource), typeof(ImageRadioButton), new PropertyMetadata(null));


   /// <summary>
   /// 选中图片
   /// </summary>
   public ImageSource CheckedImage
   {
      get => (ImageSource)GetValue(CheckedImageProperty);
      set => SetValue(CheckedImageProperty, value);
   }

   // Using a DependencyProperty as the backing store for CheckedImage.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty CheckedImageProperty =
       DependencyProperty.Register("CheckedImage", typeof(ImageSource), typeof(ImageRadioButton), new PropertyMetadata(null));

   /// <summary>
   /// 图片和文字描述的间隔
   /// </summary>
   public Thickness Gap
   {
      get => (Thickness)GetValue(GapProperty);
      set => SetValue(GapProperty, value);
   }

   // Using a DependencyProperty as the backing store for Gap.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty GapProperty =
       DependencyProperty.Register("Gap", typeof(Thickness), typeof(ImageRadioButton), new PropertyMetadata(new Thickness(0,5,0,0)));

   /// <summary>
   /// 排列方向
   /// </summary>
   public Orientation Orientation
   {
      get => (Orientation)GetValue(OrientationProperty);
      set => SetValue(OrientationProperty, value);
   }

   // Using a DependencyProperty as the backing store for Orientation.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty OrientationProperty =
       DependencyProperty.Register("Orientation", typeof(Orientation), typeof(ImageRadioButton), new PropertyMetadata(Orientation.Vertical));



   /// <summary>
   /// 选中时的前景画刷。
   /// </summary>
   public Brush CheckedForeground
   {
      get => (Brush)GetValue(CheckedForegroundProperty);
      set => SetValue(CheckedForegroundProperty, value);
   }

   // Using a DependencyProperty as the backing store for CheckedForeground.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty CheckedForegroundProperty =
       DependencyProperty.Register("CheckedForeground", typeof(Brush), typeof(ImageRadioButton), new PropertyMetadata(null));



   /// <summary>
   /// 选中背景色
   /// </summary>
   public Brush CheckedBrush
   {
      get => (Brush)GetValue(CheckedBrushProperty);
      set => SetValue(CheckedBrushProperty, value);
   }

   // Using a DependencyProperty as the backing store for CheckedBrush.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty CheckedBrushProperty =
       DependencyProperty.Register("CheckedBrush", typeof(Brush), typeof(ImageRadioButton), new PropertyMetadata(null));

   /// <summary>
   /// 图像高度。
   /// </summary>
   public double ImageHeight
   {
      get => (double)GetValue(ImageHeightProperty);
      set => SetValue(ImageHeightProperty, value);
   }

   // Using a DependencyProperty as the backing store for ImageHeight.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty ImageHeightProperty =
       DependencyProperty.Register("ImageHeight", typeof(double), typeof(ImageRadioButton), new PropertyMetadata(30d));


   /// <summary>
   /// 图像宽度。
   /// </summary>
   public double ImageWidth
   {
      get => (double)GetValue(ImageWidthProperty);
      set => SetValue(ImageWidthProperty, value);
   }

   // Using a DependencyProperty as the backing store for ImageWidth.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty ImageWidthProperty =
       DependencyProperty.Register("ImageWidth", typeof(double), typeof(ImageRadioButton), new PropertyMetadata(30d));


}
