using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Ivi.Visa;

namespace BarChip.Hardware.Visa;

/// <summary>基于现代 IVI VISA.NET 的消息字节传输实现，保留原生 EOI/EOM 消息结束信号并支持带外 Device Clear。</summary>
public sealed class VisaCommunication : CommunicationBase
{
    private readonly string _resource;
    private IMessageBasedSession? _session;
    private int _cachedTimeout = -1;
    private bool? _cachedTermCharEnabled;
    private byte? _cachedTermChar;

    /// <summary>使用指定 VISA 连接配置初始化传输实例。</summary>
    /// <param name="option">VISA 资源配置。</param>
    public VisaCommunication(VisaOption option) : base(option)
    {
        if (string.IsNullOrWhiteSpace(option.ResourceName))
            throw new ArgumentException("VISA 资源名称不能为空。", nameof(option));
        _ = option.ConnectionMode;
        _resource = option.ResourceName.Trim();
    }

    /// <inheritdoc />
    public override bool SupportsClear => true;

    /// <inheritdoc />
    protected override void OpenCore()
    {
        var session = VisaSessionManager.Open(_resource, ConnectTimeout);
        if (session is not IMessageBasedSession messageSession)
        {
            session.Dispose();
            throw new NotSupportedException("VISA 资源不是消息通信会话。");
        }
        _session = messageSession;
        _session.TimeoutMilliseconds = DefaultTimeout;
        _session.SendEndEnabled = true;
        _cachedTimeout = DefaultTimeout;
        _cachedTermCharEnabled = null;
        _cachedTermChar = null;
        // 打开连接不自动 Clear；初始化由具体型号决定。
    }

    /// <inheritdoc />
    protected override void WriteCore(byte[] data, int timeout)
    {
        EnsureTimeout(timeout);
        try { _session!.RawIO.Write(data); }
        catch (IOTimeoutException error) { throw new TimeoutException("VISA 写入超时。", error); }
        catch (NativeVisaException error) when (error.ErrorCode == NativeErrorCode.Timeout)
        { throw new TimeoutException("VISA 写入超时。", error); }
    }

    /// <inheritdoc />
    protected override CommunicationReadResult ReadCore(byte[] buffer, int offset, int count, int timeout, byte? textTerminator)
    {
        EnsureTimeout(timeout);
        EnsureTerminationCharacter(textTerminator);
        try
        {
            _session!.RawIO.Read(buffer, offset, count, out var actualCount, out var readStatus);
            return new((int)actualCount, readStatus != ReadStatus.MaximumCountReached);
        }
        catch (IOTimeoutException error) { throw new TimeoutException("VISA 读取超时。", error); }
        catch (NativeVisaException error) when (error.ErrorCode == NativeErrorCode.Timeout)
        { throw new TimeoutException("VISA 读取超时。", error); }
    }

    /// <inheritdoc />
    protected override void ClearCore(int timeout)
    {
        EnsureTimeout(timeout);
        try { _session!.Clear(); }
        catch (IOTimeoutException error) { throw new TimeoutException("VISA 设备清除超时。", error); }
        catch (NativeVisaException error) when (error.ErrorCode == NativeErrorCode.Timeout)
        { throw new TimeoutException("VISA 设备清除超时。", error); }
    }

    /// <inheritdoc />
    protected override void CloseCore()
    {
        var session = _session;
        _session = null;
        _cachedTimeout = -1;
        _cachedTermCharEnabled = null;
        _cachedTermChar = null;
        session?.Dispose();
    }

    private void EnsureTimeout(int timeout)
    {
        if (_cachedTimeout == timeout) return;
        _session!.TimeoutMilliseconds = timeout;
        _cachedTimeout = timeout;
    }

    private void EnsureTerminationCharacter(byte? textTerminator)
    {
        var enabled = textTerminator.HasValue;
        if (textTerminator.HasValue && _cachedTermChar != textTerminator.Value)
        {
            _session!.TerminationCharacter = textTerminator.Value;
            _cachedTermChar = textTerminator.Value;
        }
        if (_cachedTermCharEnabled != enabled)
        {
            _session!.TerminationCharacterEnabled = enabled;
            _cachedTermCharEnabled = enabled;
        }
    }
}
