using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>通道借用整机的连接，记录本次输出的关断操作和确认状态。</summary>
public abstract class SmuChannel : ISmuChannel
{
    private Action? _shutdown;
    private bool _outputOffConfirmed;

    /// <summary>本通道借用连接和共享触发资源的父仪器。</summary>
    protected internal SourceMeter Instrument { get; }
    /// <summary>驱动用于寻址的通道标识，具体格式由型号决定。</summary>
    protected internal string ProtocolAddress { get; }
    /// <inheritdoc />
    public int PhysicalNumber { get; }
    /// <inheritdoc />
    public string Name { get; }
    /// <summary>最近一次输出是否已从设备成功查询并确认关断。</summary>
    public bool IsOutputOffConfirmed
    {
        get { lock (Instrument.ChannelSync) return _outputOffConfirmed; }
    }

    protected SmuChannel(SourceMeter instrument, int physicalNumber, string name, string protocolAddress)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (physicalNumber < 1) throw new ArgumentOutOfRangeException(nameof(physicalNumber));
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(protocolAddress))
            throw new ArgumentException("通道名称和协议地址不能为空。");
        Instrument = instrument;
        PhysicalNumber = physicalNumber;
        Name = name.Trim();
        ProtocolAddress = protocolAddress;
    }

    /// <summary>开始持续输出，登记稍后关断时要执行的仪器操作。</summary>
    protected void StartOutput(Action start, Action shutdown, bool exclusive, CommandOptions options)
        => RunOutput(() => { start(); return 0; }, shutdown, exclusive, keepOutput: true, options);

    /// <summary>在通道事务中运行输出，失败时用独立通信预算尝试收尾。</summary>
    protected T RunOutput<T>(Func<T> operation, Action shutdown, bool exclusive, bool keepOutput,
        CommandOptions? options)
    {
        lock (Instrument.ChannelSync)
        {
            var started = false;
            T result;
            try
            {
                result = Instrument.ChannelTransaction(this, () =>
                {
                    Instrument.BeginChannelRun(this, exclusive);
                    // 命令可能部分执行。先登记关断操作，再下发输出命令。
                    _shutdown = shutdown;
                    _outputOffConfirmed = false;
                    started = true;
                    return operation();
                }, options);
            }
            catch (Exception error) when (started)
            {
                try { DisableOutput(); }
                catch (Exception cleanup) { error.Data["OutputShutdownError"] = cleanup; }
                error.Data["OutputOffConfirmed"] = _outputOffConfirmed;
                throw;
            }

            if (!keepOutput) DisableOutput();
            return result;
        }
    }

    /// <summary>关闭此会话启用的输出，关断使用独立的通信超时。</summary>
    public void DisableOutput()
    {
        lock (Instrument.ChannelSync)
        {
            if (_shutdown is not { } shutdown) return;
            try
            {
                Instrument.ChannelTransaction(this, () => { shutdown(); return 0; });
                _outputOffConfirmed = true;
            }
            catch (Exception error)
            {
                Instrument.FaultRun(error);
                throw;
            }
            finally
            {
                _shutdown = null;
                Instrument.EndChannelRun(this);
            }
        }
    }
}
