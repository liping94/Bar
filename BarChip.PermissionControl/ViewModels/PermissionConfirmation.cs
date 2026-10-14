using System.Windows;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// ViewModel 删除命令使用的统一确认入口。
/// </summary>
internal static class PermissionConfirmation
{
   internal static bool Confirm(string message)
   {
      return MessageBox.Show(
         message,
         "确认操作",
         MessageBoxButton.YesNo,
         MessageBoxImage.Warning,
         MessageBoxResult.No) == MessageBoxResult.Yes;
   }
}
