using System.Net.Sockets;

namespace TcpCommunication;

/// <summary>
/// 基于 <see cref="TcpClient" /> 的默认 TCP 传输实现。
/// </summary>
internal sealed class TcpClientTransport : IDisposable
{
    private readonly string _host;
    private readonly int _port;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private bool _disposed;

    /// <summary>
    /// 创建指定远端地址的 TCP 传输实例。
    /// </summary>
    /// <param name="host">远端服务器地址。</param>
    /// <param name="port">远端服务器端口。</param>
    public TcpClientTransport(string host, int port)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new ArgumentException("远端服务器地址不能为空。", nameof(host));
        }

        if (port < 1 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        _host = host;
        _port = port;
    }

    /// <inheritdoc />
    public bool IsConnected => _client?.Connected == true && _stream != null;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        if (IsConnected)
        {
            return;
        }

        await DisconnectAsync().ConfigureAwait(false);
        var client = new TcpClient();
        try
        {
            await TaskCompatibility.WaitAsync(
                    client.ConnectAsync(_host, _port),
                    cancellationToken)
                .ConfigureAwait(false);

            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();
            _client = client;
            _stream = client.GetStream();
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public Task SendAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        if (buffer == null)
        {
            throw new ArgumentNullException(nameof(buffer));
        }

        ThrowIfDisposed();
        return GetStream().WriteAsync(buffer, 0, buffer.Length, cancellationToken);
    }

    public Task<int> ReceiveAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken)
    {
        if (buffer == null)
        {
            throw new ArgumentNullException(nameof(buffer));
        }

        ThrowIfDisposed();
        return GetStream().ReadAsync(buffer, offset, count, cancellationToken);
    }

    public Task DisconnectAsync()
    {
        var stream = _stream;
        var client = _client;
        _stream = null;
        _client = null;

        stream?.Dispose();
        client?.Close();
        client?.Dispose();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = DisconnectAsync();
    }

    private NetworkStream GetStream()
    {
        if (_stream == null)
        {
            throw new InvalidOperationException("TCP 连接尚未建立。" );
        }

        return _stream;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TcpClientTransport));
        }
    }
}
