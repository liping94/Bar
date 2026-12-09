using System.Diagnostics;
using System.Net.Sockets;
using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware.Core.Implements;

/// <summary>TCP 字节传输，不假设一次接收就是一条响应。</summary>
public sealed class TcpCommunication : CommunicationBase
{
    private readonly string _host;
    private readonly int _port;
    private readonly int? _dstPort;
    private TcpClient? _client;
    private NetworkStream? _stream;

    public TcpCommunication(LanOption option) : base(option)
    {
        if (string.IsNullOrWhiteSpace(option.IpAddress)) throw new ArgumentException("IP 地址不能为空。");
        if (option.Port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(option.Port));
        if (option.DeadSocketTerminationPort is { } dstPort && (dstPort is < 1 or > 65535 || dstPort == option.Port))
            throw new ArgumentOutOfRangeException(nameof(option.DeadSocketTerminationPort), "DST 端口须为 1–65535 且不能与主端口相同。");
        _host = option.IpAddress.Trim();
        _port = option.Port;
        _dstPort = option.DeadSocketTerminationPort;
    }

    /// <summary>向仪器 Dead Socket Termination 端口发起短暂 TCP 连接后立即断开，释放残留的僵死会话。</summary>
    public static void SendDeadSocketTermination(string host, int dstPort = 5030, int timeoutMs = 2000)
    {
        if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("IP 地址不能为空。", nameof(host));
        if (dstPort is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(dstPort));
        if (timeoutMs <= 0) throw new ArgumentOutOfRangeException(nameof(timeoutMs));

        using var client = new TcpClient { NoDelay = true };
        using var timeout = new CancellationTokenSource(timeoutMs);
        try
        {
            client.ConnectAsync(host.Trim(), dstPort, timeout.Token).AsTask().GetAwaiter().GetResult();
        }
        catch (OperationCanceledException error)
        {
            throw new TimeoutException($"连接 DST 端口 {host}:{dstPort} 超时。", error);
        }
    }

    protected override void OpenCore()
    {
        try
        {
            ConnectPrimary();
        }
        catch (Exception error) when (_dstPort.HasValue && (error is SocketException or TimeoutException))
        {
            // 主端口被上次异常断连占住时，触发一次 DST 端口释放后再重试。
            try { SendDeadSocketTermination(_host, _dstPort.Value, Math.Min(ConnectTimeout, 2000)); }
            catch (Exception dstError) { Trace.TraceWarning($"发送 DST 清理信号失败（{_host}:{_dstPort.Value}）：{dstError.Message}"); }
            Thread.Sleep(50);
            ConnectPrimary();
        }
    }

    private void ConnectPrimary()
    {
        var client = new TcpClient { NoDelay = true };
        using var timeout = new CancellationTokenSource(ConnectTimeout);
        try
        {
            client.ConnectAsync(_host, _port, timeout.Token).AsTask().GetAwaiter().GetResult();
            _client = client;
            _stream = client.GetStream();
        }
        catch (OperationCanceledException error)
        {
            client.Dispose();
            throw new TimeoutException($"连接 {_host}:{_port} 超时。", error);
        }
        catch
        {
            client.Dispose();
            throw;
        }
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
