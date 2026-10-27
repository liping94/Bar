namespace TcpCommunication;

/// <summary>
/// 使用委托快速创建 TCP 拦截器。 适合在应用层实现简单日志或耗时统计等 AOP 逻辑。
/// </summary>
public sealed class DelegateTcpInterceptor : ITcpInterceptor
{
    private readonly Func<TcpInvocationContext, TcpInvocationDelegate, Task> _handler;

    /// <summary>
    /// 使用指定处理委托创建拦截器。
    /// </summary>
    /// <param name="handler">拦截处理委托。</param>
    public DelegateTcpInterceptor(
        Func<TcpInvocationContext, TcpInvocationDelegate, Task> handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    /// <summary>
    /// 执行通信拦截逻辑，并调用后续处理链。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="next">准备替换的新内容。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task InvokeAsync(
        TcpInvocationContext context,
        TcpInvocationDelegate next)
    {
        return _handler(context, next);
    }
}
