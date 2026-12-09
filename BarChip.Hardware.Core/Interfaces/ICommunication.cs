namespace BarChip.Hardware.Core.Interfaces;

/// <summary>Faulted 会话的响应边界已不可信，必须由所有者创建新会话。</summary>
public enum CommunicationState { Closed, Open, Faulted, Disposed }
public sealed record CommunicationStateChanged(CommunicationState State, Exception? Error);
/// <summary>保留 VISA 的原生消息结束信号。</summary>
public readonly record struct CommunicationReadResult(int Count, bool EndOfMessage = false);

/// <summary>物理字节传输。文本编码、结束符和完整交换由仪器层管理。</summary>
public interface ICommunication : IDisposable
{
    CommunicationState State { get; }
    bool IsConnected { get; }
    int DefaultTimeout { get; }
    /// <summary>借用适配器必须转发同一个会话锁。</summary>
    object SyncRoot { get; }
    event EventHandler<CommunicationStateChanged>? StateChanged;
    void Open();
    void Close();
    void Write(byte[] data, int timeoutMilliseconds);
    CommunicationReadResult Read(byte[] buffer, int offset, int count,
        int timeoutMilliseconds, byte? textTerminator = null);
    void Fault(Exception error);

    /// <summary>当前传输通道是否支持硬件带外清除（Device Clear）。</summary>
    bool SupportsClear => false;

    /// <summary>执行底层带外设备清除（例如 VISA viClear）。不支持时抛出 <see cref="NotSupportedException"/>。</summary>
    void Clear(int timeoutMilliseconds) => throw new NotSupportedException("当前通信传输不支持设备清除（Device Clear）。");
}
