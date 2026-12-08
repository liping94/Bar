using System.Windows;
using System.Windows.Controls;
using BarChip.Language;
using BarChip.Share.Uc;
using HandyControl.Controls;
using HandyControl.Data;

namespace BarChip.Share.Services;

/// <summary>
/// 基于 HandyControl Growl 的默认通知实现，统一绑定 <see cref="GrowlHost.Token"/> 宿主。
/// </summary>
public sealed class GrowlNotificationService : INotificationService
{
    /// <summary>
    /// 非 DI 控件或静态辅助入口共用的默认通知实例；应用启动时与容器单例同步。
    /// </summary>
    public static INotificationService Default { get; set; } = new GrowlNotificationService();

    /// <inheritdoc />
    public void Info(string message, int waitTime = 2, bool showCloseButton = true, bool showDateTime = false)
        => Dispatch(() => Growl.Info(CreateInfo(message, waitTime, showCloseButton, showDateTime)));

    /// <inheritdoc />
    public void Success(string message, int waitTime = 2, bool showCloseButton = true, bool showDateTime = false)
        => Dispatch(() => Growl.Success(CreateInfo(message, waitTime, showCloseButton, showDateTime)));

    /// <inheritdoc />
    public void Warning(string message, int waitTime = 3, bool showCloseButton = true, bool showDateTime = false)
        => Dispatch(() => Growl.Warning(CreateInfo(message, waitTime, showCloseButton, showDateTime)));

    /// <inheritdoc />
    public void Error(string message, int waitTime = 5, bool showCloseButton = true, bool showDateTime = false)
        => Dispatch(() => Growl.Error(CreateInfo(message, waitTime, showCloseButton, showDateTime)));

    /// <inheritdoc />
    public void Confirm(string message, Action<bool> onResult, string? confirmText = null, string? cancelText = null)
    {
        ArgumentNullException.ThrowIfNull(onResult);
        Dispatch(() => Growl.Ask(new GrowlInfo
        {
            Message = message,
            Token = GrowlHost.Token,
            ShowDateTime = false,
            ConfirmStr = confirmText ?? LangService.Instance.GetValue("TsvSure"),
            CancelStr = cancelText ?? LangService.Instance.GetValue("DbCancel"),
            ActionBeforeClose = confirmed => { onResult(confirmed); return true; }
        }));
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(string message, string? confirmText = null, string? cancelText = null,
        CancellationToken cancellationToken = default)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || cancellationToken.IsCancellationRequested)
            return false;

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => completion.TrySetResult(false));
        Panel? panel = null;
        Growl? notification = null;

        void ShowPrompt()
        {
            if (cancellationToken.IsCancellationRequested || GrowlHost.Current is not { } host) return;
            panel = host;
            // HandyControl 同步添加控件；记录新增实例，取消时只移除本条提示。
            var existing = host.Children.Cast<UIElement>().ToHashSet();
            Growl.Ask(new GrowlInfo
            {
                Message = message,
                Token = GrowlHost.Token,
                ShowDateTime = false,
                ConfirmStr = confirmText ?? LangService.Instance.GetValue("TsvSure"),
                CancelStr = cancelText ?? LangService.Instance.GetValue("DbCancel"),
                ActionBeforeClose = confirmed => { completion.TrySetResult(confirmed); return true; }
            });
            notification = host.Children.OfType<Growl>().FirstOrDefault(item => !existing.Contains(item));
        }

        if (dispatcher.CheckAccess()) ShowPrompt();
        else dispatcher.Invoke(ShowPrompt);

        if (notification is null) return false;
        try { return await completion.Task; }
        finally
        {
            if (cancellationToken.IsCancellationRequested && !dispatcher.HasShutdownStarted)
                dispatcher.Invoke(() => panel?.Children.Remove(notification));
        }
    }

    private static GrowlInfo CreateInfo(string message, int waitTime, bool showCloseButton, bool showDateTime) => new()
    {
        Message = message,
        Token = GrowlHost.Token,
        WaitTime = waitTime,
        ShowCloseButton = showCloseButton,
        ShowDateTime = showDateTime
    };

    private static void Dispatch(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return;
        if (dispatcher.CheckAccess()) action();
        else dispatcher.BeginInvoke(action);
    }
}
