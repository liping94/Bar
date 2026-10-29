using HandyControl.Controls;
using HandyControl.Data;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>通过 Growl 的确认回调异步返回结果，不阻塞界面线程。</summary>
public static class PermissionConfirmation
{
   public static async Task<bool> ConfirmAsync(string message, string? token = null, CancellationToken cancellationToken = default)
   {
      if (cancellationToken.IsCancellationRequested) return false;
      var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var registration = cancellationToken.Register(() => completion.TrySetResult(false));
      Growl.Ask(new GrowlInfo
      {
         Message = message,
         Token = token,
         ConfirmStr = BarChip.Language.LangService.Instance.GetValue("TsvSure"),
         CancelStr = BarChip.Language.LangService.Instance.GetValue("DbCancel"),
         ActionBeforeClose = confirmed => { completion.TrySetResult(confirmed); return true; }
      });
      return await completion.Task;
   }
}
