namespace TcpCommunication;

public enum TcpConnectionState { Disconnected, Connecting, Connected, Reconnecting, Failed, Disposed }

public sealed class TcpConnectionStateChangedEventArgs : EventArgs
{
    public TcpConnectionStateChangedEventArgs(TcpConnectionState state, Exception? error = null)
    { State = state; Error = error; }
    public TcpConnectionState State { get; }
    public Exception? Error { get; }
}
