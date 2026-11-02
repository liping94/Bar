using System.Windows;
using System.Windows.Controls;
using BarChip.Share.Uc;
using HandyControl.Controls;
using HandyControl.Data;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>通过 HomePage Growl 的确认回调异步返回结果，取消时只移除当前提示。</summary>
public static class PermissionConfirmation
{
   public static async Task<bool> ConfirmAsync(string message, CancellationToken cancellationToken = default)
   {
      var dispatcher = Application.Current?.Dispatcher;
      if (dispatcher is null || cancellationToken.IsCancellationRequested) return false;
      var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var registration = cancellationToken.Register(() => completion.TrySetResult(false));
      Panel? panel = null;
      Growl? notification = null;
      dispatcher.Invoke(() =>
      {
         if (cancellationToken.IsCancellationRequested || GrowlHost.Current is not { } host) return;
         panel = host;
         // HandyControl 同步添加控件；记录新增实例，不能清空共享宿主中的其它消息。
         var existing = host.Children.Cast<UIElement>().ToHashSet();
         Growl.Ask(new GrowlInfo
         {
            Message = message,
            Token = GrowlHost.Token,
            ShowDateTime = false,
            ConfirmStr = BarChip.Language.LangService.Instance.GetValue("TsvSure"),
            CancelStr = BarChip.Language.LangService.Instance.GetValue("DbCancel"),
            ActionBeforeClose = confirmed => { completion.TrySetResult(confirmed); return true; }
         });
         notification = host.Children.OfType<Growl>().FirstOrDefault(item => !existing.Contains(item));
      });
      if (notification is null) return false;
      try { return await completion.Task; }
      finally
      {
         if (cancellationToken.IsCancellationRequested && !dispatcher.HasShutdownStarted)
            dispatcher.Invoke(() => panel?.Children.Remove(notification));
      }
   }
}
