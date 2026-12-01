using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;
using NationalInstruments.VisaNS;

namespace Instrument.Implements;

/// <summary>VISA 字节传输，保留原生 EOI/EOM。</summary>
public sealed class VisaCommunication : CommunicationBase
{
    private readonly string _resource;
    private MessageBasedSession? _session;

    public VisaCommunication(VisaOption option) : base(option)
    {
        if (string.IsNullOrWhiteSpace(option.ResourceName)) throw new ArgumentException("VISA 资源名称不能为空。");
        _ = option.ConnectionMode;
        _resource = option.ResourceName.Trim();
    }

    protected override void OpenCore()
    {
        var session = ResourceManager.GetLocalManager().Open(_resource, AccessModes.NoLock, ConnectTimeout);
        if (session is not MessageBasedSession messageSession)
        {
            session.Dispose();
            throw new NotSupportedException("VISA 资源不是消息通信会话。");
        }
        _session = messageSession;
        _session.Timeout = DefaultTimeout;
        _session.SendEndEnabled = true;
        // 打开连接不自动 Clear；初始化由具体型号决定。
    }

    protected override void WriteCore(byte[] data, int timeout)
    {
        _session!.Timeout = timeout;
        try { _session.Write(data); }
        catch (VisaException error) when (error.ErrorCode == VisaStatusCode.ErrorTimeout)
        { throw new TimeoutException("VISA 写入超时。", error); }
    }

    protected override CommunicationReadResult ReadCore(byte[] buffer, int offset, int count, int timeout, byte? textTerminator)
    {
        _session!.Timeout = timeout;
        _session.TerminationCharacterEnabled = textTerminator.HasValue;
        if (textTerminator.HasValue) _session.TerminationCharacter = textTerminator.Value;
        try
        {
            var bytes = _session.ReadByteArray(count);
            Array.Copy(bytes, 0, buffer, offset, bytes.Length);
            return new(bytes.Length, _session.LastStatus != VisaStatusCode.SuccessMaxCountRead);
        }
        catch (VisaException error) when (error.ErrorCode == VisaStatusCode.ErrorTimeout)
        { throw new TimeoutException("VISA 读取超时。", error); }
        finally { _session.TerminationCharacterEnabled = false; }
    }

    protected override void CloseCore()
    {
        var session = _session; _session = null;
        session?.Dispose();
    }
}
