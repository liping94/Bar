namespace TcpCommunication;

public enum TcpConnectionState { Disconnected, Connecting, Connected, Reconnecting, Failed, Disposed }

public sealed class TcpConnectionStateChangedEventArgs : EventArgs
{
    /// <summary>
    /// 初始化 TcpConnectionStateChangedEventArgs 实例。
    /// </summary>
    /// <param name="state">运行状态。</param>
    /// <param name="error">错误信息。</param>
    public TcpConnectionStateChangedEventArgs(TcpConnectionState state, Exception? error = null)
    { State = state; Error = error; }
    /// <summary>
    /// 运行状态。
    /// </summary>
    public TcpConnectionState State { get; }
    /// <summary>
    /// 错误信息。
    /// </summary>
    public Exception? Error { get; }
}
