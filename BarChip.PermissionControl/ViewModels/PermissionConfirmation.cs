using BarChip.Share.Services;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>通过 HomePage 统一通知服务的确认回调异步返回结果，取消时只移除当前提示。</summary>
public static class PermissionConfirmation
{
   public static Task<bool> ConfirmAsync(string message, CancellationToken cancellationToken = default)
      => GrowlNotificationService.Default.ConfirmAsync(message, cancellationToken: cancellationToken);
}
