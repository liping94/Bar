using System.Net.Sockets;
using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware.Core.Implements;

/// <summary>TCP 字节传输，不假设一次接收就是一条响应。</summary>
public sealed class TcpCommunication : CommunicationBase
{
    private readonly string _host;
    private readonly int _port;
    private TcpClient? _client;
    private NetworkStream? _stream;

    public TcpCommunication(LanOption option) : base(option)
    {
        if (string.IsNullOrWhiteSpace(option.IpAddress)) throw new ArgumentException("IP 地址不能为空。");
        if (option.Port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(option.Port));
        _host = option.IpAddress.Trim();
        _port = option.Port;
    }

    protected override void OpenCore()
    {
        _client = new TcpClient { NoDelay = true };
        using var timeout = new CancellationTokenSource(ConnectTimeout);
        try { _client.ConnectAsync(_host, _port, timeout.Token).AsTask().GetAwaiter().GetResult(); }
        catch (OperationCanceledException error) { throw new TimeoutException($"连接 {_host}:{_port} 超时。", error); }
        _stream = _client.GetStream();
    }

    protected override void WriteCore(byte[] data, int timeout)
    {
        _stream!.WriteTimeout = timeout;
        _stream.Write(data, 0, data.Length);
    }

    protected override CommunicationReadResult ReadCore(byte[] buffer, int offset, int count, int timeout, byte? textTerminator)
    {
        _stream!.ReadTimeout = timeout;
        return new(_stream.Read(buffer, offset, count));
    }

    protected override void CloseCore()
    {
        var stream = _stream; var client = _client;
        _stream = null; _client = null;
        try { stream?.Dispose(); }
        finally { client?.Dispose(); }
    }
}
