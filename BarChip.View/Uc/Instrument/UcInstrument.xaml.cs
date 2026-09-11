using System.Windows;
using System.Windows.Controls;

namespace ViewModule.Uc.Instrument
{
   /// <summary>
   /// UcInstrument.xaml 的交互逻辑
   /// </summary>
   public partial class UcInstrument : UserControl
   {
      public UcInstrument()
      {
         InitializeComponent();
      }

      /// <summary>
      /// 标题
      /// </summary>
      public string Title
      {
         get { return (string)GetValue(TitleProperty); }
         set { SetValue(TitleProperty, value); }
      }

      // Using a DependencyProperty as the backing store for Title.  This enables animation, styling, binding, etc...
      public static readonly DependencyProperty TitleProperty =
          DependencyProperty.Register("Title", typeof(string), typeof(UcInstrument), new PropertyMetadata("硬件"));



   }
}
