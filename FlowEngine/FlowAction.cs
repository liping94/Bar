namespace FlowEngine;

/// <summary>
/// 强类型流程 Action 的基类。
/// Action 可以从强类型上下文读取输入，并把结果写回同一个业务数据对象。
/// </summary>
/// <typeparam name="TData">Action 所使用的业务数据类型。</typeparam>
public abstract class FlowAction<TData> : IFlowAction
    where TData : class
{
    /// <summary>
    /// 获取 Action 名称。默认使用具体类型名称。
    /// </summary>
    public virtual string Name => GetType().Name;

    /// <summary>
    /// 执行具体 Action。
    /// </summary>
    /// <param name="context">当前流程的强类型上下文。</param>
    /// <param name="cancellationToken">流程终止令牌。</param>
    /// <returns>表示异步 Action 的任务。</returns>
    protected abstract Task ExecuteAsync(
        ProcessContext<TData> context,
        CancellationToken cancellationToken);

    /// <summary>
    /// 将通用上下文检查并转换为当前 Action 所需的强类型上下文。
    /// </summary>
    /// <param name="context">通用流程上下文。</param>
    /// <param name="cancellationToken">流程终止令牌。</param>
    /// <returns>表示异步 Action 的任务。</returns>
    async Task IFlowAction.ExecuteAsync(
        IProcessContext context,
        CancellationToken cancellationToken)
    {
        if (context == null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        if (context is not ProcessContext<TData> typedContext)
        {
            var actualDataType = "未知类型";
            try
            {
                actualDataType = context.GetData<object>().GetType().FullName
                    ?? actualDataType;
            }
            catch (InvalidOperationException)
            {
            }

            throw new InvalidOperationException(
                $"Action“{Name}”需要业务数据类型“{typeof(TData).FullName}”，" +
                $"但当前流程提供的是“{actualDataType}”。");
        }

        await ExecuteAsync(typedContext, cancellationToken)
            .ConfigureAwait(false);
    }
}
