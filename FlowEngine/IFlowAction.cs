namespace FlowEngine;

/// <summary>
/// 表示工位中一个独立执行的步骤。
/// 每个 Action 自己负责实现，可以调用设备、测试仪器、PLC、
/// 运动控制器或其他外部服务。
/// </summary>
public interface IFlowAction
{
    /// <summary>
    /// 获取用于日志和错误信息的显示名称。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 执行当前 Action。
    /// </summary>
    /// <param name="context">流程运行时上下文，包含当前流程实例的业务数据。</param>
    /// <param name="cancellationToken">流程停止时会取消的令牌。</param>
    /// <returns>表示异步 Action 的任务。</returns>
    Task ExecuteAsync(
        IProcessContext context,
        CancellationToken cancellationToken);
}
