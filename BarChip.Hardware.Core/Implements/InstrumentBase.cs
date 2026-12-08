using System.Diagnostics;
using System.Text;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace BarChip.Hardware.Core.Implements;

/// <summary>仪器唯一收发入口；同一物理会话共用锁、接收缓冲和完整操作预算。</summary>
public abstract class InstrumentBase : IInstrument
{
    private readonly Queue<byte> _received = new();
    private bool _nativeEnd;
    private bool _disposed;
    private Operation? _operation;
    protected ICommunication Communication { get; }
    protected object SessionSync => Communication.SyncRoot;
    protected virtual string CommandTerminator => "\n";
    protected virtual string ResponseTerminator => "\n";
    protected virtual Encoding CommandEncoding { get; } =
        Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

    protected InstrumentBase(InstrumentOption options)
    {
      InstrumentConnectionCapabilities.Validate(GetType(), options);
        Communication = CommunicationFactory.Create(options);
    }

    public bool IsConnected => !_disposed && Communication.IsConnected;

    public virtual void Open()
    {
        lock (SessionSync)
        {
            ThrowIfDisposed();
            if (IsConnected) return;
            Communication.Open();
            _received.Clear();
            _nativeEnd = false;
        }
    }

    public virtual void Close()
    {
        lock (SessionSync)
        {
            if (_disposed) return;
            try { Communication.Close(); }
            finally { _received.Clear(); _nativeEnd = false; }
        }
    }

    public virtual void Dispose()
    {
        lock (SessionSync)
        {
            if (_disposed) return;
            try { Communication.Dispose(); }
            finally { _disposed = true; _received.Clear(); }
        }
        GC.SuppressFinalize(this);
    }

    public void Execute(string command, CommandOptions? options = null)
    {
        ValidateCommand(command);
        Transaction(() => { WriteText(command); return 0; }, options);
    }

    public string Query(string command, CommandOptions? options = null)
    {
        ValidateCommand(command);
        return Transaction(() => { WriteText(command, expectsResponse: true); return ReadFrame(); }, options);
    }

    public string Read(CommandOptions? options = null) => Transaction(ReadFrame, options);

    /// <summary>同一预算和会话锁覆盖全部响应，其他查询不能取走其中一行。</summary>
    protected internal string[] QueryLines(string command, int count, CommandOptions? options = null)
    {
        ValidateCommand(command);
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        return Transaction(() =>
        {
            ValidateResponseCount(count);
            WriteText(command, expectsResponse: true);
            return ReadLinesCore(count);
        }, options);
    }

    protected internal string[] ReadLines(int count, CommandOptions? options = null)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        return Transaction(() => ReadLinesCore(count), options);
    }

    protected internal byte[] ReadBytes(int count, CommandOptions? options = null)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        return Transaction(() => ReadBytesCore(count), options);
    }

    protected internal byte[] QueryBytes(string command, int count, CommandOptions? options = null)
    {
        ValidateCommand(command);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        return Transaction(() =>
        {
            ValidateResponseCount(count);
            WriteText(command, expectsResponse: count > 0);
            return ReadBytesCore(count);
        }, options);
    }

    /// <summary>派生驱动将配置、查询、解析作为一次交换；嵌套调用不会重置超时。</summary>
    protected internal T Transaction<T>(Func<T> action, CommandOptions? options = null)
        => InTransaction(action, options, null);

    /// <summary>轮询或解析期间检查外层事务的取消和总超时，须在事务内部调用。</summary>
    protected void CheckOperation()
    {
        if (_operation is null) throw new InvalidOperationException("当前没有仪器交换事务。");
        _operation.Check();
    }

    /// <summary>取得外层事务剩余预算，供同步触发的另一台仪器复用。</summary>
    protected TimeSpan RemainingOperationTime()
    {
        if (_operation is null) throw new InvalidOperationException("当前没有仪器交换事务。");
        return TimeSpan.FromMilliseconds(_operation.RemainingMilliseconds());
    }

    /// <summary>在会话锁内检查本次调用来源，通用仪器默认允许访问。</summary>
    private protected virtual void ValidateTransaction(object? owner) { }

    private protected T InTransaction<T>(Func<T> action, CommandOptions? options, object? owner)
    {
        ArgumentNullException.ThrowIfNull(action);
        // 在获取锁之前开始计时，排队也算本次交换的预算。
        var requested = new Operation(options, Communication.DefaultTimeout);
        var entered = false;
        var outer = false;
        try
        {
            while (!entered)
            {
                requested.Check();
                entered = Monitor.TryEnter(SessionSync, Math.Min(50, requested.RemainingMilliseconds()));
            }
            ThrowIfDisposed();
            EnsureConnected();
            owner ??= _operation?.Owner;
            ValidateTransaction(owner);
            outer = _operation is null;
            if (outer) { requested.Owner = owner; _operation = requested; }
            _operation!.Check();
            return action();
        }
        catch (Exception error)
        {
            if (outer && _operation is { } operation
                && (error is IOException or InvalidDataException
                    || error is TimeoutException or OperationCanceledException
                       && (operation.WritePending || operation.ResponsePending)))
            {
                Communication.Fault(error);
                _received.Clear();
                _nativeEnd = false;
            }
            if (outer && error is IOException or InvalidDataException or TimeoutException)
                throw new InstrumentCommunicationException("仪器交换失败。", error);
            throw;
        }
        finally
        {
            if (outer) _operation = null;
            if (entered) Monitor.Exit(SessionSync);
        }
    }

    private void WriteText(string command, bool expectsResponse = false)
    {
        if (_received.Count != 0 || _nativeEnd)
            throw new InvalidDataException("还有未消费的响应，禁止发送下一条命令。请使用完整的多行读取。");
        var bytes = CommandEncoding.GetBytes(command.TrimEnd('\r', '\n') + CommandTerminator);
        var operation = _operation!;
        var remaining = operation.RemainingMilliseconds();
        // 必须在写入前登记响应归属：写完即取消时，迟到响应也不能留给下一次查询。
        operation.ResponsePending |= expectsResponse;
        operation.WritePending = true;
        try
        {
            Communication.Write(bytes, remaining);
            operation.WritePending = false;
        }
        catch (Exception error) when (error is not IOException and not TimeoutException and not OperationCanceledException)
        { throw new InstrumentCommunicationException("发送仪器命令失败。", error); }
        operation.Check();
    }

    private string[] ReadLinesCore(int count)
    {
        ValidateResponseCount(count);
        var lines = new string[count];
        for (var index = 0; index < count; index++) lines[index] = ReadFrame();
        return lines;
    }

    private string ReadFrame()
    {
        var terminator = CommandEncoding.GetBytes(ResponseTerminator);
        if (terminator.Length == 0) throw new InvalidOperationException("文本响应结束符不能为空。");
        var bytes = new List<byte>();
        var operation = _operation!;
        operation.ResponsePending = true;
        while (true)
        {
            operation.Check();
            if (_received.Count == 0)
            {
                if (_nativeEnd)
                {
                    _nativeEnd = false;
                    operation.ResponsePending = false;
                    return CommandEncoding.GetString(bytes.ToArray());
                }
                FillBuffer(terminator[^1]);
                continue;
            }
            bytes.Add(_received.Dequeue());
            operation.CountByte();
            if (bytes.Count < terminator.Length) continue;
            var complete = true;
            for (var index = 0; index < terminator.Length; index++)
                if (bytes[bytes.Count - terminator.Length + index] != terminator[index]) { complete = false; break; }
            if (!complete) continue;
            bytes.RemoveRange(bytes.Count - terminator.Length, terminator.Length);
            if (ResponseTerminator == "\n" && bytes.Count > 0 && bytes[^1] == '\r') bytes.RemoveAt(bytes.Count - 1);
            if (_received.Count == 0) _nativeEnd = false;
            operation.ResponsePending = false;
            return CommandEncoding.GetString(bytes.ToArray());
        }
    }

    private byte[] ReadBytesCore(int count)
    {
        var operation = _operation!;
        ValidateResponseCount(count);
        var result = new byte[count];
        if (count == 0) return result;
        operation.ResponsePending = true;
        var position = 0;
        while (position < count)
        {
            operation.Check();
            if (_received.Count == 0)
            {
                if (_nativeEnd) throw new InvalidDataException("VISA 消息提前结束，未收到指定长度的数据。");
                FillBuffer(null, Math.Min(4096, count - position));
                continue;
            }
            result[position++] = _received.Dequeue();
            operation.CountByte();
        }
        if (_received.Count == 0) _nativeEnd = false;
        operation.ResponsePending = false;
        return result;
    }

    private void FillBuffer(byte? terminator, int size = 4096)
    {
        var operation = _operation!;
        var remaining = operation.RemainingMilliseconds();
        var buffer = new byte[size];
        CommunicationReadResult read;
        try { read = Communication.Read(buffer, 0, buffer.Length, remaining, terminator); }
        catch (Exception error) when (error is not IOException and not TimeoutException and not OperationCanceledException)
        { throw new InstrumentCommunicationException("读取仪器响应失败。", error); }
        for (var index = 0; index < read.Count; index++) _received.Enqueue(buffer[index]);
        _nativeEnd = read.EndOfMessage;
        operation.Check();
    }

    private static void ValidateCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) throw new ArgumentException("命令不能为空。", nameof(command));
    }

    private void ValidateResponseCount(int count)
    {
        if (count > _operation!.Limit) throw new ArgumentOutOfRangeException(nameof(count), "请求数量超过本次响应上限。");
    }

    private protected void EnsureConnected()
    {
        if (!IsConnected) throw new InstrumentNotConnectedException();
    }

    private protected void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(GetType().Name);
    }

    private sealed class Operation
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly TimeSpan _timeout;
        private readonly CancellationToken _token;
        private int _bytes;
        public int Limit { get; }
        public bool WritePending { get; set; }
        public bool ResponsePending { get; set; }
        public object? Owner { get; set; }
        public Operation(CommandOptions? options, int defaultTimeout)
        {
            _timeout = options?.Timeout ?? TimeSpan.FromMilliseconds(defaultTimeout);
            if (_timeout <= TimeSpan.Zero || _timeout.TotalMilliseconds > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(options), "交换超时必须为正数且不能超过 Int32 毫秒范围。");
            Limit = options?.MaxResponseBytes ?? 16 * 1024 * 1024;
            if (Limit <= 0) throw new ArgumentOutOfRangeException(nameof(options), "响应长度上限必须为正数。");
            _token = options?.CancellationToken ?? default;
        }
        public void Check()
        {
            _token.ThrowIfCancellationRequested();
            if (_clock.Elapsed >= _timeout) throw new TimeoutException("完整仪器交换超过总时限。");
        }
        public int RemainingMilliseconds()
        {
            Check();
            return Math.Max(1, (int)Math.Ceiling((_timeout - _clock.Elapsed).TotalMilliseconds));
        }
        public void CountByte()
        {
            if (++_bytes > Limit) throw new InvalidDataException("仪器响应超过允许的长度。");
        }
    }
}
