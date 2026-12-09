namespace BarChip.Hardware.Core.Interfaces;

/// <summary>仪器文本命令交互的跟踪方向。</summary>
public enum InstrumentTraceDirection
{
    /// <summary>向仪器发送命令。</summary>
    Send,
    /// <summary>从仪器接收响应。</summary>
    Receive,
    /// <summary>命令发送或响应读取期间发生异常。</summary>
    Error
}

/// <summary>记录仪器单次收发命令与耗时，便于现场联调与协议排障。</summary>
/// <param name="Timestamp">记录产生时间。</param>
/// <param name="Direction">交互方向。</param>
/// <param name="Content">发送命令或接收到的原始响应文本；出错时为引发异常的命令或摘要。</param>
/// <param name="Duration">本次物理读写耗时。</param>
/// <param name="Error">发生异常时的原始错误对象。</param>
public sealed record InstrumentTraceEvent(
    DateTimeOffset Timestamp,
    InstrumentTraceDirection Direction,
    string Content,
    TimeSpan Duration,
    Exception? Error = null);
