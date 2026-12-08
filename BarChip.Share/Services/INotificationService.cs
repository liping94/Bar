namespace BarChip.Share.Services;

/// <summary>
/// 应用统一消息提示与确认交互契约，集中承载 <c>HomePage</c> 通知宿主规则。
/// </summary>
public interface INotificationService
{
    /// <summary>显示普通信息提示。</summary>
    void Info(string message, int waitTime = 2, bool showCloseButton = true, bool showDateTime = false);

    /// <summary>显示成功提示。</summary>
    void Success(string message, int waitTime = 2, bool showCloseButton = true, bool showDateTime = false);

    /// <summary>显示警告提示。</summary>
    void Warning(string message, int waitTime = 3, bool showCloseButton = true, bool showDateTime = false);

    /// <summary>显示错误提示。</summary>
    void Error(string message, int waitTime = 5, bool showCloseButton = true, bool showDateTime = false);

    /// <summary>弹出确认提示并通过回调返回用户选择。</summary>
    void Confirm(string message, Action<bool> onResult, string? confirmText = null, string? cancelText = null);

    /// <summary>异步弹出确认提示；取消令牌触发时仅移除当前提示控件，不清空共享宿主。</summary>
    Task<bool> ConfirmAsync(string message, string? confirmText = null, string? cancelText = null,
        CancellationToken cancellationToken = default);
}
