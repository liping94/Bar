using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HandyControl.Controls;
using HandyControl.Interactivity;
using BarChip.PermissionControl.ViewModels;
using WpfPasswordBox = System.Windows.Controls.PasswordBox;

namespace BarChip.PermissionControl.Views;

/// <summary>
/// 模块、用户和角色权限的统一 WPF 配置控件。
/// </summary>
public partial class PermissionManagementView : UserControl
{
   private INotifyCollectionChanged? _roleAssignmentsCollection;
   private UserPermissionManagementViewModel? _userPasswordViewModel;
   private bool _isSyncingRoleTransfer;
   private bool _isRoleTransferSyncQueued;
   private bool _isSyncingUserPassword;

   /// <summary>
   /// 创建权限管理控件。DataContext 由 XAML 中的 ViewModel 创建。
   /// </summary>
   public PermissionManagementView()
   {
      InitializeComponent();
   }

   private void RoleTransfer_OnLoaded(object sender, RoutedEventArgs e)
   {
      SubscribeRoleAssignmentsCollection();
      QueueRoleTransferSync();
   }

   private void UserPasswordBox_OnLoaded(object sender, RoutedEventArgs e)
   {
      SubscribeUserPasswordViewModel();
      SyncUserPasswordBox();
   }

   private void UserPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
   {
      if (_isSyncingUserPassword ||
          sender is not WpfPasswordBox passwordBox ||
          passwordBox.DataContext is not UserPermissionManagementViewModel viewModel)
      {
         return;
      }

      viewModel.Password = passwordBox.Password;
   }

   private void RoleTransfer_OnDataContextChanged(
      object sender,
      DependencyPropertyChangedEventArgs e)
   {
      SubscribeRoleAssignmentsCollection();
      QueueRoleTransferSync();
   }

   private void RoleAssignmentsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
      QueueRoleTransferSync();

   private void RoleTransfer_OnTransferredItemsChanged(
      object sender,
      SelectionChangedEventArgs e)
   {
      if (_isSyncingRoleTransfer ||
          RoleTransfer.DataContext is not UserPermissionManagementViewModel viewModel)
      {
         return;
      }

      var transferred = RoleTransfer.TransferredItems?
         .OfType<RoleAssignmentItemViewModel>()
         .ToHashSet() ?? new HashSet<RoleAssignmentItemViewModel>();

      foreach (var assignment in viewModel.RoleAssignments)
         assignment.IsAssigned = transferred.Contains(assignment);
   }

   private void SubscribeRoleAssignmentsCollection()
   {
      if (_roleAssignmentsCollection is not null)
         _roleAssignmentsCollection.CollectionChanged -= RoleAssignmentsCollectionChanged;

      _roleAssignmentsCollection = RoleTransfer.DataContext is UserPermissionManagementViewModel viewModel
         ? viewModel.RoleAssignments
         : null;

      if (_roleAssignmentsCollection is not null)
         _roleAssignmentsCollection.CollectionChanged += RoleAssignmentsCollectionChanged;
   }

   private void SubscribeUserPasswordViewModel()
   {
      if (_userPasswordViewModel is not null)
         _userPasswordViewModel.PropertyChanged -= UserPasswordViewModelOnPropertyChanged;

      _userPasswordViewModel = UserPasswordBox.DataContext as UserPermissionManagementViewModel;

      if (_userPasswordViewModel is not null)
         _userPasswordViewModel.PropertyChanged += UserPasswordViewModelOnPropertyChanged;
   }

   private void UserPasswordViewModelOnPropertyChanged(
      object? sender,
      PropertyChangedEventArgs e)
   {
      if (e.PropertyName != nameof(UserPermissionManagementViewModel.Password))
         return;

      SyncUserPasswordBox();
   }

   private void SyncUserPasswordBox()
   {
      if (_userPasswordViewModel is null ||
          UserPasswordBox.Password == _userPasswordViewModel.Password)
      {
         return;
      }

      _isSyncingUserPassword = true;
      try
      {
         UserPasswordBox.Password = _userPasswordViewModel.Password;
      }
      finally
      {
         _isSyncingUserPassword = false;
      }
   }

   private void QueueRoleTransferSync()
   {
      if (_isRoleTransferSyncQueued)
         return;

      _isRoleTransferSyncQueued = true;
      Dispatcher.BeginInvoke(SyncRoleTransfer, DispatcherPriority.Loaded);
   }

   private void SyncRoleTransfer()
   {
      _isRoleTransferSyncQueued = false;
      if (RoleTransfer.DataContext is not UserPermissionManagementViewModel viewModel)
         return;

      _isSyncingRoleTransfer = true;
      try
      {
         RoleTransfer.ApplyTemplate();
         RoleTransfer.UpdateLayout();

         if (RoleTransfer.Template.FindName("PART_SelectedListBox", RoleTransfer) is ListBox selectedListBox)
            selectedListBox.Items.Clear();

         RoleTransfer.SelectedItems.Clear();
         foreach (var item in RoleTransfer.Items)
         {
            if (RoleTransfer.ItemContainerGenerator.ContainerFromItem(item) is not TransferItem transferItem)
               continue;

            transferItem.SetCurrentValue(TransferItem.IsTransferredProperty, false);
            transferItem.SetCurrentValue(ListBoxItem.IsSelectedProperty, false);
         }

         foreach (var assignment in viewModel.RoleAssignments.Where(item => item.IsAssigned))
            RoleTransfer.SelectedItems.Add(assignment);

         if (RoleTransfer.SelectedItems.Count > 0 &&
             ControlCommands.Selected.CanExecute(null, RoleTransfer))
         {
            ControlCommands.Selected.Execute(null, RoleTransfer);
         }
      }
      finally
      {
         _isSyncingRoleTransfer = false;
      }
   }
}
