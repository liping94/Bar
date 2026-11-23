using BarChip.Flow.Runtime;

namespace BarChip.View.ViewModels.Flow;

/// <summary>
/// 初始化 FlowRunStepViewModel 实例。
/// </summary>
/// <param name="nodeId">流程节点标识。</param>
/// <param name="name">名称。</param>
public sealed class FlowRunStepViewModel(Guid nodeId, string name) : Share.Localization.LocalizedBindableBase
{
    private FlowNodeRunState _state = FlowNodeRunState.Pending;
    private TimeSpan _elapsed;
    private string? _error;
    /// <summary>
    /// 流程节点标识。
    /// </summary>
    public Guid NodeId { get; } = nodeId;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; } = name;
    /// <summary>
    /// 运行状态。
    /// </summary>
    public FlowNodeRunState State => _state;
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string? Error => _error;
    /// <summary>
    /// 状态说明文本。
    /// </summary>
    [Language.LocalizedProperty] public string StatusText => $"{StateText(State)}" + (_elapsed > TimeSpan.Zero ? $" · {_elapsed.TotalSeconds:F2}s" : "");
    /// <summary>
    /// 更新当前对象的显示或运行状态。
    /// </summary>
    /// <param name="progress">执行进度。</param>
    internal void Update(FlowNodeRunProgress progress)
    {
        _state = progress.State; _elapsed = progress.Elapsed; _error = progress.Error;
        RaisePropertyChanged(nameof(State)); RaisePropertyChanged(nameof(StatusText)); RaisePropertyChanged(nameof(Error));
    }
    /// <summary>
    /// 将流程状态转换为界面文字。
    /// </summary>
    /// <param name="state">运行状态。</param>
    /// <returns>流程状态对应的显示文字。</returns>
    public static string StateText(FlowNodeRunState state) => state switch
    {
        FlowNodeRunState.Skipped => "已跳过",
        FlowNodeRunState.Waiting => "等待信号",
        FlowNodeRunState.Pending => Language.LangService.Instance.GetValue("UiWaitingToRun"), FlowNodeRunState.Running => Language.LangService.Instance.GetValue("UiRunning"),
        FlowNodeRunState.Completed => Language.LangService.Instance.GetValue("UiCompleted2"), FlowNodeRunState.Failed => Language.LangService.Instance.GetValue("UiFailed"),
        FlowNodeRunState.Cancelled => Language.LangService.Instance.GetValue("UiStopped"), FlowNodeRunState.NotExecuted => Language.LangService.Instance.GetValue("UiNotRun"), _ => ""
    };
}
