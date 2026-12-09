using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>管理源表物理通道集合、会话互斥、生命周期与多通道并发资源仲裁。</summary>
public abstract class SourceMeter : InstrumentBase, ISourceMeter
{
    private readonly SortedDictionary<int, SmuChannel> _channels = new();
    private readonly HashSet<SmuChannel> _runningChannels = new(ReferenceEqualityComparer.Instance);
    private SmuChannel? _exclusiveChannel;
    private string? _identity;

    /// <summary>按连接配置初始化源表驱动。调用方通过 Open 或 OpenAsync 打开连接。</summary>
    /// <param name="options">仪器连接配置。</param>
    protected SourceMeter(InstrumentOption options) : base(options)
        => ConnectionMode = options.ConnectionMode;

    /// <inheritdoc />
    public abstract SourceMeterCapabilities Capabilities { get; }

    /// <inheritdoc />
    public InstrumentConnectionMode ConnectionMode { get; }

    /// <inheritdoc />
    public string? Identity => IsConnected ? Volatile.Read(ref _identity) : null;

    /// <inheritdoc />
    public int ChannelCount { get { lock (SessionSync) return _channels.Count; } }

    internal object ChannelSync => SessionSync;

    /// <inheritdoc />
    public IReadOnlyCollection<ISmuChannel> Channels
    {
        get { lock (SessionSync) return Array.AsReadOnly<ISmuChannel>([.. _channels.Values]); }
    }

    /// <inheritdoc />
    public ISmuChannel Channel(int physicalNumber)
    {
        lock (SessionSync)
        {
            if (_channels.TryGetValue(physicalNumber, out var channel)) return channel;
            throw new KeyNotFoundException($"仪器 {GetType().Name} 未定义物理通道 {physicalNumber}。");
        }
    }

    /// <inheritdoc />
    public ISmuChannel Channel(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("通道名称不能为空。", nameof(name));
        lock (SessionSync)
        {
            var channelName = name.Trim();
            return _channels.Values.FirstOrDefault(channel =>
                string.Equals(channel.Name, channelName, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"仪器 {GetType().Name} 未定义通道 {name}。");
        }
    }

    /// <inheritdoc />
    public Task OpenAsync(CancellationToken cancellationToken = default)
        => Task.Run(Open, cancellationToken);

    /// <inheritdoc />
    public Task CloseAsync(CancellationToken cancellationToken = default)
        => Task.Run(Close, cancellationToken);

    /// <inheritdoc />
    public Task ReconnectAsync(CancellationToken cancellationToken = default)
        => Task.Run(Reconnect, cancellationToken);

    /// <inheritdoc />
    public Task InitializeAsync(CommandOptions? options = null)
        => Task.Run(() => Transaction(() =>
        {
            if (_identity is not null) return 0;
            PrepareSessionCore();
            var identity = Query("*IDN?").Trim();
            ValidateIdentity(identity);
            InitializeProtocolCore();
            Volatile.Write(ref _identity, identity);
            return 0;
        }, options), options?.CancellationToken ?? default);

    /// <inheritdoc />
    public Task ResetAsync(CommandOptions? options = null)
        => Task.Run(() => Transaction(() =>
        {
            if (_runningChannels.Count != 0)
                throw new InvalidOperationException("请先停止正在运行的通道再执行复位。");
            Execute("*RST");
            return 0;
        }, options), options?.CancellationToken ?? default);

    /// <inheritdoc />
    public Task ClearStatusAsync(CommandOptions? options = null)
        => Task.Run(() => { Execute("*CLS"); return 0; }, options?.CancellationToken ?? default);

    /// <inheritdoc />
    public Task ClearDeviceAsync(CommandOptions? options = null)
        => Task.Run(() => { ClearDevice(options); return 0; }, options?.CancellationToken ?? default);

    /// <inheritdoc />
    public void DisableAllOutputs()
    {
        Exception? failure = null;
        lock (SessionSync)
        {
            foreach (var channel in _channels.Values)
            {
                try { channel.DisableOutput(); }
                catch (Exception error)
                {
                    if (failure is null) failure = error;
                    else failure.Data[$"Shutdown/{channel.Name}"] = error;
                }
            }
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <summary>向基类注册具体的物理通道实例，同时保证物理编号、逻辑名与协议地址不重复。</summary>
    protected void RegisterChannel(SmuChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        lock (SessionSync)
        {
            if (!ReferenceEquals(channel.Instrument, this))
                throw new ArgumentException("通道必须使用当前源表的连接。", nameof(channel));
            if (_channels.Values.Any(c => c.ProtocolAddress == channel.ProtocolAddress))
                throw new ArgumentException("通道协议地址重复。", nameof(channel));
            if (_channels.Values.Any(c => string.Equals(c.Name, channel.Name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"通道 {channel.Name} 重复。");
            if (!_channels.TryAdd(channel.PhysicalNumber, channel))
                throw new InvalidOperationException($"物理通道 {channel.PhysicalNumber} 重复。");
        }
    }

    /// <summary>在初始化核对 <c>*IDN?</c> 身份前准备远控会话（例如关闭交互提示符）。</summary>
    protected virtual void PrepareSessionCore() { }

    /// <summary>在初始化核对 <c>*IDN?</c> 身份时由子类校验返回文本是否匹配目标型号。</summary>
    protected virtual void ValidateIdentity(string identity) { }

    /// <summary>在核对身份通过后执行型号专属的协议初始化。</summary>
    protected virtual void InitializeProtocolCore() { }

    internal void CheckOperationBudget() => CheckOperation();

    internal T ChannelTransaction<T>(SmuChannel owner, Func<T> action, CommandOptions? options = null)
        => InTransaction(action, options, owner);

    private protected override void ValidateTransaction(object? owner)
    {
        // 有固定输出时仍允许其他通道采样。独占触发期间只能访问触发通道。
        if (_runningChannels.Count != 0 && owner is null
            || _exclusiveChannel is not null && !ReferenceEquals(_exclusiveChannel, owner))
            throw new InvalidOperationException("通道运行期间不能插入无关的原始命令或其他通道查询。");
    }

    // 在通道事务内调用。
    internal bool IsExclusiveChannel(SmuChannel channel) => ReferenceEquals(_exclusiveChannel, channel);

    internal void BeginChannelRun(SmuChannel channel, bool exclusive)
    {
        lock (SessionSync)
        {
            ThrowIfDisposed();
            EnsureConnected();
            if (_runningChannels.Contains(channel)) throw new InvalidOperationException("通道已经启动。");
            // 多个固定直流通道可同时输出；脉冲和扫描共用触发资源，整机只允许一个运行。
            if (_exclusiveChannel is not null || exclusive && _runningChannels.Count != 0)
                throw new InvalidOperationException("源表的共享触发或响应资源已被占用。");
            _runningChannels.Add(channel);
            if (exclusive) _exclusiveChannel = channel;
        }
    }

    internal void EndChannelRun(SmuChannel channel)
    {
        lock (SessionSync)
        {
            _runningChannels.Remove(channel);
            if (ReferenceEquals(_exclusiveChannel, channel)) _exclusiveChannel = null;
        }
    }

    /// <summary>停止输出未确认时，禁止继续复用这个会话启动其他运行。</summary>
    internal void FaultRun(Exception error) => Communication.Fault(error);

    /// <summary>关闭连接并清除缓存的身份；若仍有通道输出中则拒绝关闭。</summary>
    public override void Close()
    {
        lock (SessionSync)
        {
            if (_runningChannels.Count != 0) throw new InvalidOperationException("请先停止正在运行的通道。");
            try { base.Close(); }
            finally
            {
                if (!IsConnected) _identity = null;
            }
        }
    }

    /// <summary>重建底层连接并清除缓存的设备身份；若仍有通道运行中则拒绝重连。</summary>
    public override void Reconnect()
    {
        lock (SessionSync)
        {
            if (_runningChannels.Count != 0)
                throw new InvalidOperationException("请先停止正在运行的通道再重连。");
            try { base.Reconnect(); }
            finally { _identity = null; }
        }
    }

    /// <summary>安全关闭全部已启用的通道后再释放底层通信资源。</summary>
    public override void Dispose()
    {
        Exception? failure = null;
        lock (SessionSync)
        {
            // 停止全部通道后再释放连接，清理失败仍要继续处理其余通道。
            foreach (var channel in _channels.Values)
            {
                try { channel.DisableOutput(); }
                catch (Exception error)
                {
                    if (failure is null) failure = error;
                    else failure.Data[$"Shutdown/{channel.Name}"] = error;
                }
            }
            try { base.Dispose(); }
            catch (Exception error)
            {
                if (failure is null) failure = error;
                else failure.Data["DisposeError"] = error;
            }
            finally { _runningChannels.Clear(); _exclusiveChannel = null; _identity = null; }
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
