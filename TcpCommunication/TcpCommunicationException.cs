namespace TcpCommunication;

/// <summary>
/// 表示 TCP 连接在请求完成前关闭时引发的异常。
/// </summary>
public sealed class TcpConnectionClosedException : IOException
{
    /// <summary>
    /// 使用指定原因创建异常。
    /// </summary>
    /// <param name="message">连接关闭说明。</param>
    /// <param name="innerException">内部异常。</param>
    public TcpConnectionClosedException(
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// 表示收到的 TCP 报文不符合当前协议时引发的异常。
/// </summary>
public sealed class TcpProtocolException : Exception
{
    /// <summary>
    /// 使用指定说明创建异常。
    /// </summary>
    /// <param name="message">协议错误说明。</param>
    /// <param name="innerException">内部异常。</param>
    public TcpProtocolException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
