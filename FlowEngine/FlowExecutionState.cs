namespace FlowEngine;

/// <summary>
/// 表示一次流程执行的生命周期状态。
/// </summary>
public enum FlowExecutionState
{
    /// <summary>
    /// 执行器已创建，但尚未启动。
    /// </summary>
    Created,

    /// <summary>
    /// 流程正在执行。
    /// </summary>
    Running,

    /// <summary>
    /// 流程正在等待继续指令。
    /// </summary>
    Paused,

    /// <summary>
    /// 已收到停止指令，终止信号正在传递。
    /// </summary>
    Stopping,

    /// <summary>
    /// 所有工位和 Action 均执行成功。
    /// </summary>
    Completed,

    /// <summary>
    /// 流程被停止，或外部终止令牌被取消。
    /// </summary>
    Cancelled,

    /// <summary>
    /// 某个 Action 失败，流程带错误停止。
    /// </summary>
    Failed,

    /// <summary>节点主动结束流程；结束处理已执行，剩余步骤没有执行。</summary>
    EndedEarly
}
