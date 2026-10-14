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
      public LoginView()
      {
         InitializeComponent();
         MouseDown += (sender, args) =>
         {
            if (args.LeftButton == MouseButtonState.Pressed)
               Window.GetWindow(this)?.DragMove();
         };
      }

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
