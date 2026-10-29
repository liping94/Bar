using System.Windows;
using System.Windows.Input;

namespace BarChip.View.Views
{
   /// <summary>
   /// LoginView.xaml 的交互逻辑
   /// </summary>
   public partial class LoginView
   {
      /// <summary>
      /// 初始化 LoginView 实例。
      /// </summary>
      public LoginView()
      {
         InitializeComponent();
         MouseDown += (sender, args) =>
         {
            if (args.LeftButton == MouseButtonState.Pressed)
               Window.GetWindow(this)?.DragMove();
         };
      }

   }
}