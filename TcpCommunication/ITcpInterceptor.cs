namespace TcpCommunication;

/// <summary>
/// 表示 TCP 请求调用链的拦截器。
/// 通过实现该接口可以加入日志、耗时统计、追踪或权限检查等 AOP 横切逻辑。
/// </summary>
public interface ITcpInterceptor
{
    /// <summary>
    /// 执行当前拦截逻辑，并按需调用后续处理器。
    /// </summary>
    /// <param name="context">当前请求调用上下文。</param>
    /// <param name="next">后续拦截器或最终发送处理器。</param>
    /// <returns>表示拦截过程的异步任务。</returns>
    Task InvokeAsync(
        TcpInvocationContext context,
        TcpInvocationDelegate next);
}

/// <summary>
/// 表示 TCP 拦截器链中的后续处理器。
/// </summary>
/// <param name="context">当前请求调用上下文。</param>
/// <returns>表示后续处理过程的异步任务。</returns>
public delegate Task TcpInvocationDelegate(TcpInvocationContext context);
