using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using BarChip.PermissionControl.ViewModels;
namespace BarChip.PermissionControl.Views;
public partial class PermissionManagementView : UserControl
{
   private UsersRolesViewModel? _model;
   /// <summary>
   /// 初始化 PermissionManagementView 实例。
   /// </summary>
   public PermissionManagementView()
   {
      InitializeComponent();
      Loaded += (_, _) => Subscribe();
      DataContextChanged += (_, _) => Subscribe();
      Unloaded += (_, _) => { if (_model is not null) { _model.CancelConfirmation(); _model.PropertyChanged -= Changed; _model.Password = ""; } UserPasswordBox.Clear(); _model = null; };
   }
   /// <summary>
   /// 订阅当前对象所需的变化事件。
   /// </summary>
   private void Subscribe()
   {
      if (_model is not null) _model.PropertyChanged -= Changed;
      _model = DataContext as UsersRolesViewModel;
      if (_model is not null) _model.PropertyChanged += Changed;
      UserPasswordBox.Clear();
   }
   /// <summary>
   /// 在配置变化后同步关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void Changed(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName == nameof(UsersRolesViewModel.Password) && _model?.Password.Length == 0) UserPasswordBox.Clear();
   }
   /// <summary>
   /// 在密码变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void PasswordChanged(object sender, RoutedEventArgs e)
   {
      if (DataContext is UsersRolesViewModel model && model.Password != UserPasswordBox.Password) model.Password = UserPasswordBox.Password;
   }
}
