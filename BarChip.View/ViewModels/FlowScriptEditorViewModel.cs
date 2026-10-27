using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 FlowScriptEditorViewModel 实例。
/// </summary>
/// <param name="title">标题。</param>
public sealed class FlowScriptEditorViewModel(string title) : IDialogResultable<string?>
{
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; } = title;
    /// <summary>
    /// 操作结果。
    /// </summary>
    public string? Result { get; set; }
    /// <summary>
    /// 关闭窗口的回调。
    /// </summary>
    public Action? CloseAction { get; set; }
    /// <summary>
    /// 取消操作命令。
    /// </summary>
    public IRelayCommand CancelCommand => new RelayCommand(() => { Result = null; CloseAction?.Invoke(); });
}
