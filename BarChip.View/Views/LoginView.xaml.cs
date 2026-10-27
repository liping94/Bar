using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BarChip.View.ViewModels;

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

      /// <summary>
      /// 将密码控件输入同步到登录视图模型。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void PasswordInput_OnPasswordChanged(object sender, RoutedEventArgs e)
      {
         if (DataContext is LoginViewModel viewModel &&
             sender is PasswordBox passwordBox)
         {
            viewModel.Password = passwordBox.Password;
         }
      }
   }
}
