namespace FlowEngine;

/// <summary>
/// 流程执行期间某个 Action 失败时抛出的异常。
/// </summary>
public sealed class FlowActionExecutionException : Exception
{
    /// <summary>
    /// 初始化 Action 执行异常。
    /// </summary>
    /// <param name="processName">失败的流程名称。</param>
    /// <param name="stationName">包含失败 Action 的工位。</param>
    /// <param name="action">失败的 Action 实例。</param>
    /// <param name="innerException">Action 原始异常。</param>
    public FlowActionExecutionException(
        string processName,
        string stationName,
        IFlowAction action,
        Exception innerException)
        : base(
            $"流程“{processName}”在工位“{stationName}”的 Action“{action.Name}”执行失败。",
            innerException)
    {
        ProcessName = processName;
        StationName = stationName;
        ActionName = action.Name;
        Action = action;
    }

    /// <summary>
    /// 获取失败的流程名称。
    /// </summary>
    public string ProcessName { get; }

    /// <summary>
    /// 获取包含失败 Action 的工位。
    /// </summary>
    public string StationName { get; }

    /// <summary>
    /// 获取失败的 Action 名称。
    /// </summary>
    public string ActionName { get; }

    /// <summary>
    /// 获取失败的 Action 实例。
    /// </summary>
    public IFlowAction Action { get; }
}
