using Instrument.Interfaces;
using NationalInstruments.VisaNS;

namespace Instrument.Implements;

/// <summary>
/// 基于 VISA 的文本通信实现。
/// </summary>
public sealed class VisaCommunication : ICommunication
{
    private readonly string _resourceName;
    private readonly int _timeout;
    private readonly SerialCommunicationOptions? _serialOptions;
    private IMessageBasedSession? _session;
    private const int BufferSize = 1024*1024;

    /// <summary>
    /// 创建 VISA 通信对象。
    /// </summary>
    /// <param name="resourceName">VISA 资源名称，例如 TCPIP0::192.168.1.10::inst0::INSTR。</param>
    /// <param name="timeout">打开连接及通信读写的超时时间，单位 ms。</param>
    /// <param name="serialOptions">串口会话参数，其它连接方式留空。</param>
    public VisaCommunication(string resourceName, int timeout = 3000, SerialCommunicationOptions? serialOptions = null)
    {
        if (string.IsNullOrWhiteSpace(resourceName))
            throw new ArgumentException("VISA 资源名称不能为空", nameof(resourceName));
        if (timeout <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeout));

        _resourceName = resourceName;
        _timeout = timeout;
        _serialOptions = serialOptions;
    }

    /// <summary>
    /// 获取 VISA 会话是否已打开。
    /// </summary>
    public bool IsConnected => _session is not null;

    /// <summary>
    /// 打开 VISA 会话。
    /// </summary>
    public void Open()
    {
        if (IsConnected)
            return;

        try
        {
            _session = (IMessageBasedSession)
                ResourceManager.GetLocalManager().Open(_resourceName, AccessModes.NoLock, _timeout);
            if (_serialOptions is not null)
            {
                if (_session is not SerialSession serial)
                    throw new InvalidOperationException("配置的 VISA 资源不是串口会话。");
                serial.BaudRate = _serialOptions.BaudRate;
                serial.DataBits = _serialOptions.DataBits;
                serial.Parity = Enum.Parse<Parity>(_serialOptions.Parity);
                serial.StopBits = Enum.Parse<StopBitType>(_serialOptions.StopBits);
                serial.FlowControl = Enum.Parse<FlowControlTypes>(_serialOptions.FlowControl);
            }
            _session.TerminationCharacter = 10;
            _session.TerminationCharacterEnabled = true;
            _session.SendEndEnabled = true;
            _session.DefaultBufferSize = BufferSize;
            TrySetTimeout(_session, _timeout);
            _session.Clear();
        }
        catch (Exception exception)
        {
            Close();
            throw new InvalidOperationException(
                $"无法打开 VISA 地址[{_resourceName}]: {exception.Message}",
                exception);
        }
    }
    
    /// <summary>
    /// 写入一条命令文本。
    /// </summary>
    /// <param name="command">要发送到仪表的完整命令文本。</param>
    public void Write(string command)
    {
        CheckStatus();
        _session!.Write($"{command}");
    }

    /// <summary>
    /// 读取一条响应文本。
    /// </summary>
    /// <returns>仪表返回的响应文本。</returns>
    public string Read()
    {
        CheckStatus();
        return _session!.ReadString().Trim();
    }

    /// <summary>
    /// 写入一条命令并读取响应。
    /// </summary>
    /// <param name="command">要发送到仪表的完整查询命令。</param>
    /// <returns>仪表返回的响应文本。</returns>
    public string Query(string command)
    {
        CheckStatus();
        return _session!.Query(command).Trim();
    }

    /// <summary>
    /// 关闭 VISA 会话。
    /// </summary>
    public void Close()
    {
        var session = _session;
        _session = null;

        if (session is null)
            return;

        var disposeMethod = session.GetType().GetMethod("Dispose");
        if (disposeMethod is not null)
        {
            disposeMethod.Invoke(session, null);
            return;
        }

        var closeMethod = session.GetType().GetMethod("Close");
        closeMethod?.Invoke(session, null);
    }

    /// <summary>
    /// 释放 VISA 通信资源。
    /// </summary>
    public void Dispose() => Close();

    /// <summary>
    /// 尝试设置 VISA 会话的通信超时。
    /// </summary>
    /// <param name="session">数据库会话。</param>
    /// <param name="timeout">超时时间。</param>
    private static void TrySetTimeout(IMessageBasedSession session, int timeout)
    {
        var property = session.GetType().GetProperty("TimeoutMilliseconds")
            ?? session.GetType().GetProperty("Timeout");
        if (property is not null && property.CanWrite)
            property.SetValue(session, timeout);
    }

    /// <summary>
    /// 检查通信对象的连接和释放状态。
    /// </summary>
    private void CheckStatus()
    {
        if (!IsConnected)
            throw new InvalidOperationException("VISA 通信连接未打开或已中断");
    }
}
