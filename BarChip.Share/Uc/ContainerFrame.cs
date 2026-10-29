using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BarChip.Share.Uc;

public class ContainerFrame : ContentControl
{
   /// <summary>
   /// 初始化 ContainerFrame 实例。
   /// </summary>
   static ContainerFrame()
   {
      DefaultStyleKeyProperty.OverrideMetadata(typeof(ContainerFrame), new FrameworkPropertyMetadata(typeof(ContainerFrame)));
   }

   /// <summary>
   /// 标题
   /// </summary>

   public string Title
   {
      get => (string)GetValue(TitleProperty);
      set => SetValue(TitleProperty, value);
   }

   // Using a DependencyProperty as the backing store for Title.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty TitleProperty =
      DependencyProperty.Register("Title", typeof(string), typeof(ContainerFrame), new PropertyMetadata(null));


   /// <summary>
   /// 背景色
   /// </summary>
   public Brush TitleBackground
   {
      get => (Brush)GetValue(TitleBackgroundProperty);
      set => SetValue(TitleBackgroundProperty, value);
   }

   // Using a DependencyProperty as the backing store for TitleBackground.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty TitleBackgroundProperty =
      DependencyProperty.Register("TitleBackground", typeof(Brush), typeof(ContainerFrame), new PropertyMetadata(null));



   /// <summary>
   /// 内容区域的背景画刷。
   /// </summary>
   public Brush BodyBrush
   {
      get => (Brush)GetValue(BodyBrushProperty);
      set => SetValue(BodyBrushProperty, value);
   }

   // Using a DependencyProperty as the backing store for BodyBrush.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty BodyBrushProperty =
       DependencyProperty.Register("BodyBrush", typeof(Brush), typeof(ContainerFrame), new PropertyMetadata(null));




   /// <summary>
   /// 标题栏高度。
   /// </summary>
   public double TitleHeight
   {
      get => (double)GetValue(TitleHeightProperty);
      set => SetValue(TitleHeightProperty, value);
   }

   // Using a DependencyProperty as the backing store for TitleHeight.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty TitleHeightProperty =
      DependencyProperty.Register("TitleHeight", typeof(double), typeof(ContainerFrame), new PropertyMetadata(30d));




   /// <summary>
   /// 标题栏圆角。
   /// </summary>
   public CornerRadius TitleRadius
   {
      get => (CornerRadius)GetValue(TitleRadiusProperty);
      set => SetValue(TitleRadiusProperty, value);
   }

   // Using a DependencyProperty as the backing store for TitleRadius.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty TitleRadiusProperty =
       DependencyProperty.Register("TitleRadius", typeof(CornerRadius), typeof(ContainerFrame), new PropertyMetadata(new CornerRadius(8,8,0,0)));




   /// <summary>
   /// 内容区域圆角。
   /// </summary>
   public CornerRadius BodyRadius
   {
      get => (CornerRadius)GetValue(BodyRadiusProperty);
      set => SetValue(BodyRadiusProperty, value);
   }

   // Using a DependencyProperty as the backing store for BodyRadius.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty BodyRadiusProperty =
       DependencyProperty.Register("BodyRadius", typeof(CornerRadius), typeof(ContainerFrame), new PropertyMetadata(new CornerRadius(0,0, 8 ,8)));
   
   /// <summary>
   /// 内部是否显示滚动条
   /// </summary>

   public bool ScrollEnable
   {
      get => (bool)GetValue(ScrollEnableProperty);
      set => SetValue(ScrollEnableProperty, value);
   }

   // Using a DependencyProperty as the backing store for ScrollEnable.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty ScrollEnableProperty =
       DependencyProperty.Register("ScrollEnable", typeof(bool), typeof(ContainerFrame), new PropertyMetadata(false));
   
   /// <summary>
   /// 是否显示关闭按钮
   /// </summary>
   public static readonly DependencyProperty ShowCloseToolProperty = DependencyProperty.Register(
      nameof(ShowCloseTool), typeof(bool), typeof(ContainerFrame), new PropertyMetadata(false));

   /// <summary>
   /// 是否显示关闭按钮。
   /// </summary>
   public bool ShowCloseTool
   {
      get => (bool)GetValue(ShowCloseToolProperty);
      set => SetValue(ShowCloseToolProperty, value);
   }

   public static readonly DependencyProperty CloseCommandProperty = DependencyProperty.Register(
      nameof(CloseCommand), typeof(ICommand), typeof(ContainerFrame), new PropertyMetadata(default(ICommand)));
   /// <summary>
   /// 关闭按钮指令
   /// </summary>
   public ICommand CloseCommand
   {
      get => (ICommand)GetValue(CloseCommandProperty);
      set => SetValue(CloseCommandProperty, value);
   }

   public static readonly DependencyProperty CloseParameterProperty = DependencyProperty.Register(
      nameof(CloseParameter), typeof(object), typeof(ContainerFrame), new PropertyMetadata(default(object)));
  /// <summary>
  /// 关闭指令参数传递
  /// </summary>
   public object CloseParameter
   {
      get => (object)GetValue(CloseParameterProperty);
      set => SetValue(CloseParameterProperty, value);
   }



   /// <summary>
   /// 底部提示说明
   /// </summary>
   public string? Tips
   {
      get => (string?)GetValue(TipsProperty);
      set => SetValue(TipsProperty, value);
   }

   // Using a DependencyProperty as the backing store for Tips.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty TipsProperty =
       DependencyProperty.Register("Tips", typeof(string), typeof(ContainerFrame), new PropertyMetadata(null));


   /// <summary>
   /// 是否显示底部说明
   /// </summary>
   public bool ShowTip
   {
      get => (bool)GetValue(ShowTipProperty);
      set => SetValue(ShowTipProperty, value);
   }

   // Using a DependencyProperty as the backing store for ShowTip.  This enables animation, styling, binding, etc...
   public static readonly DependencyProperty ShowTipProperty =
       DependencyProperty.Register("ShowTip", typeof(bool), typeof(ContainerFrame), new PropertyMetadata(false));


}
