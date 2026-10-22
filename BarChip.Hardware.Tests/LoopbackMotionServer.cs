using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace BarChip.TestSupport;

/// <summary>仅用于集成测试：解析真实长度头/JSON 帧，默认原样返回，不代表运动业务协议。</summary>
internal sealed class LoopbackMotionServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentBag<TcpClient> _clients = new();
    private readonly ConcurrentBag<Task> _workers = new();
    private readonly Task _accept;
    private int _connections;
    public LoopbackMotionServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accept = AcceptAsync();
    }
    public int Port { get; }
    public int Connections => Volatile.Read(ref _connections);
    public ConcurrentQueue<string> Requests { get; } = new();
    public Func<string, CancellationToken, Task<string?>> Reply { get; set; } = (json, _) => Task.FromResult<string?>(json);
    public void StopAccepting() => _listener.Stop();
    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                Interlocked.Increment(ref _connections);
                _clients.Add(client);
                _workers.Add(ServeAsync(client));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }
    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                while (!_stop.IsCancellationRequested)
                {
                    var header = new byte[4];
                    await ReadExactly(stream, header, _stop.Token);
                    var length = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
                    if (length <= 0 || length > 1024 * 1024) throw new InvalidDataException("错误的长度前缀。");
                    var body = new byte[length];
                    await ReadExactly(stream, body, _stop.Token);
                    var json = Encoding.UTF8.GetString(body);
                    Requests.Enqueue(json);
                    var reply = await Reply(json, _stop.Token);
                    if (reply is null) return;
                    var bytes = Encoding.UTF8.GetBytes(reply);
                    var prefix = new[] { (byte)(bytes.Length >> 24), (byte)(bytes.Length >> 16), (byte)(bytes.Length >> 8), (byte)bytes.Length };
                    await stream.WriteAsync(prefix.AsMemory(), _stop.Token);
                    await stream.WriteAsync(bytes.AsMemory(), _stop.Token);
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or SocketException) { }
        }
    }
    private static async Task ReadExactly(NetworkStream stream, byte[] bytes, CancellationToken token)
    {
        var offset = 0;
        while (offset < bytes.Length)
        {
            var read = await stream.ReadAsync(bytes.AsMemory(offset), token);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }
    }
    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();
        foreach (var client in _clients) client.Dispose();
        await _accept;
        await Task.WhenAll(_workers);
        _stop.Dispose();
    }
}
