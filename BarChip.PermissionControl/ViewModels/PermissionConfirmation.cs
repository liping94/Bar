using System.Windows;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// ViewModel 删除命令使用的统一确认入口。
/// </summary>
internal static class PermissionConfirmation
{
   /// <summary>
   /// 确认当前编辑内容。
   /// </summary>
   /// <param name="message">提示或日志消息。</param>
   /// <returns>确认当前编辑内容是否成功。</returns>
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
