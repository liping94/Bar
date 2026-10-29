using System.Net.Sockets;
using System.Text;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// 基于 TCP 的文本通信实现。
/// </summary>
public sealed class TcpCommunication : ICommunication
{
    private readonly string _ip;
    private readonly int _port;
    private readonly int _timeout;
    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private const int BufferSize = 1024 * 1024;
  

    /// <summary>
    /// 创建 TCP 通信对象。
    /// </summary>
    /// <param name="option">网口连接配置。</param>
    public TcpCommunication(LanOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (string.IsNullOrWhiteSpace(option.IpAddress))
            throw new ArgumentException("IP 地址不能为空", nameof(option.IpAddress));
        if (option.Port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(option.Port));
        if (option.Timeout <= 0)
            throw new ArgumentOutOfRangeException(nameof(option.Timeout));

        _ip = option.IpAddress.Trim();
        _port = option.Port;
        _timeout = option.Timeout;
    }

    /// <summary>
    /// 获取 TCP 连接是否已打开。
    /// </summary>
    public bool IsConnected => _tcpClient?.Connected == true && _stream is not null;
    

    /// <summary>
    /// 打开 TCP 连接。
    /// </summary>
    public void Open()
    {
        if (IsConnected)
            return;
        Close();

        var client = new TcpClient
        {
            ReceiveTimeout = _timeout,
            SendTimeout = _timeout,
            NoDelay = true,
            SendBufferSize = BufferSize,
            ReceiveBufferSize = BufferSize,
        };
        try
        {
            var result = client.BeginConnect(_ip, _port, null, null);
            using var waitHandle = result.AsyncWaitHandle;
            if (!waitHandle.WaitOne(TimeSpan.FromMilliseconds(_timeout)))
            {
                client.Close();
                throw new TimeoutException($"{_ip}:{_port}连接超时");
            }

            client.EndConnect(result);
            _tcpClient = client;
            _stream = client.GetStream();
            _reader = new StreamReader(_stream, Encoding.ASCII, false, 1024, true);
            _writer = new StreamWriter(_stream, Encoding.ASCII, 1024, true)
            {
                AutoFlush = true
            };
        }
        catch
        {
            client.Dispose();
            Close();
            throw;
        }
    }

    /// <summary>
    /// 写入一条命令文本。
    /// </summary>
    /// <param name="command">要发送到仪表的完整命令文本。</param>
    public void Write(string command)
    {
        CheckStatus();
        _writer!.Write(command);
    }

    /// <summary>
    /// 读取一条响应文本。
    /// </summary>
    /// <returns>仪表返回的响应文本。</returns>
    public string Read()
    {
        CheckStatus();
        var response = _reader!.ReadLine();
        if (response is null)
            throw new IOException("TCP 连接已关闭，未收到仪表响应");
       
        return response.Trim();
    }

    /// <summary>
    /// 写入一条命令并读取响应。
    /// </summary>
    /// <param name="command">要发送到仪表的完整查询命令。</param>
    /// <returns>仪表返回的响应文本。</returns>
    public string Query(string command)
    {
        Write(command);
        return Read();
    }

    /// <summary>
    /// 关闭 TCP 连接。
    /// </summary>
    public void Close()
    {
        _writer?.Dispose();
        _reader?.Dispose();
        _stream?.Dispose();
        _tcpClient?.Dispose();
        _writer = null;
        _reader = null;
        _stream = null;
        _tcpClient = null;
    }

    /// <summary>
    /// 释放 TCP 通信资源。
    /// </summary>
    public void Dispose() => Close();

    /// <summary>
    /// 检查通信对象的连接和释放状态。
    /// </summary>
    private void CheckStatus()
    {
        if (!IsConnected)
            throw new InvalidOperationException("TCP 通信连接未打开或已中断");
    }
}
