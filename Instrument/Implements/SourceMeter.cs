using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>管理驱动创建的实际通道及其运行占用。</summary>
public abstract class SourceMeter(InstrumentOption options) : InstrumentBase(options), ISourceMeter
{
    private readonly SortedDictionary<int, SmuChannel> _channels = new();
    private readonly HashSet<SmuChannel> _runningChannels = new(ReferenceEqualityComparer.Instance);
    private SmuChannel? _exclusiveChannel;
    public int ChannelCount { get { lock (SessionSync) return _channels.Count; } }
    internal object ChannelSync => SessionSync;

    public IReadOnlyCollection<ISmuChannel> Channels
    {
        get { lock (SessionSync) return Array.AsReadOnly<ISmuChannel>([.. _channels.Values]); }
    }

    public ISmuChannel Channel(int physicalNumber)
    {
        lock (SessionSync)
        {
            if (_channels.TryGetValue(physicalNumber, out var channel)) return channel;
            throw new KeyNotFoundException($"仪器 {GetType().Name} 未定义物理通道 {physicalNumber}。");
        }
    }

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

    public override void Close()
    {
        lock (SessionSync)
        {
            if (_runningChannels.Count != 0) throw new InvalidOperationException("请先停止正在运行的通道。");
            base.Close();
        }
    }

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
            finally { _runningChannels.Clear(); _exclusiveChannel = null; }
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
