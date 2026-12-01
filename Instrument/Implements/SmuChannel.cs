using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>通道状态机。父仪器负责收发，通道不拥有物理连接。</summary>
public abstract class SmuChannel
    : ISmuChannel
{
    protected internal SourceMeter Instrument { get; }
    protected internal string ProtocolAddress { get; }
    public string Name { get; }
    private SmuConfiguration? _configuration;
    private SmuRunState _state;
    private bool _ownsRun;
    private bool _outputOff;
    private SmuResult? _lastResult;
    public SmuRunState State { get { lock (Instrument.ChannelSync) return _state; } }
    public bool IsOutputOffConfirmed { get { lock (Instrument.ChannelSync) return _outputOff; } }
    protected SmuConfiguration Configuration => _configuration ?? throw new InvalidOperationException("请先配置通道。");

    protected SmuChannel(SourceMeter instrument, string name, string protocolAddress)
    {
        ArgumentNullException.ThrowIfNull(instrument);
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(protocolAddress))
            throw new ArgumentException("通道名称和协议地址不能为空。");
        Instrument = instrument;
        Name = name.Trim();
        ProtocolAddress = protocolAddress;
    }

    public void Configure(SmuConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        lock (Instrument.ChannelSync)
        {
            Instrument.CheckChannelConfigurable(this);
            var snapshot = configuration.Snapshot();
            ValidateConfiguration(snapshot);
            _configuration = snapshot;
            _lastResult = null;
            _state = SmuRunState.Ready;
        }
    }

    public void Start()
    {
        lock (Instrument.ChannelSync)
        {
            _ = Configuration;
            Instrument.BeginChannelRun(this, Configuration.OutputMode == SmuOutputMode.Pulse || Configuration.Sweep is not null);
            _ownsRun = true;
            _lastResult = null;
            _outputOff = false;
            _state = SmuRunState.Running;
            try { Instrument.ChannelTransaction(this, () => { StartCore(Configuration); return 0; }); }
            catch (Exception error) { CleanupFailure(error); throw; }
        }
    }

    public SmuResult ReadResult(CancellationToken cancellationToken = default)
    {
        // 由事务获取会话锁，排队等待也响应取消并计入结果读取预算。
        try
        {
            return Instrument.ChannelTransaction(this, () =>
            {
                if (_state == SmuRunState.Completed) return _lastResult!;
                if (_state != SmuRunState.Running) throw new InvalidOperationException("通道尚未启动或已经失败。");
                var result = ReadCore(Configuration);
                if (result.Channel != Name || result.Points.Count != (Configuration.Sweep?.PointCount ?? 1)
                    || result.Points.Any(p => !double.IsFinite(p.Setpoint) || !double.IsFinite(p.CurrentAmps) || !double.IsFinite(p.VoltageVolts)))
                    throw new InstrumentCommandException("设备返回的测量点数量或数据无效。");
                _lastResult = result with
                {
                    Points = Array.AsReadOnly([.. result.Points]),
                    RawResponses = Array.AsReadOnly([.. result.RawResponses])
                };
                if (Configuration.Sweep is not null)
                {
                    if (!result.OutputOffConfirmed) throw new InstrumentCommandException("扫描完成但未确认关闭输出。");
                    _outputOff = true;
                    _state = SmuRunState.Completed;
                }
                return _lastResult;
            }, new CommandOptions
            {
                Timeout = _configuration?.ResultTimeout,
                CancellationToken = cancellationToken,
                MaxResponseBytes = _configuration?.MaxResponseBytes ?? 16 * 1024 * 1024
            });
        }
        catch (Exception error)
        {
            lock (Instrument.ChannelSync)
                if (_ownsRun) CleanupFailure(error);
            throw;
        }
    }
    public void Stop()
    {
        lock (Instrument.ChannelSync)
        {
            if (!_ownsRun) return;
            try
            {
                Instrument.ChannelTransaction(this, () => { StopCore(Configuration); return 0; });
                _outputOff = true;
                _state = SmuRunState.Ready;
            }
            catch (Exception error)
            {
                _outputOff = false;
                _state = SmuRunState.Faulted;
                Instrument.FaultRun(error);
                throw;
            }
            finally { _ownsRun = false; Instrument.EndChannelRun(this); }
        }
    }

    private void CleanupFailure(Exception error)
    {
        try { Stop(); }
        catch (Exception cleanup) { error.Data["OutputShutdownError"] = cleanup; }
        _state = SmuRunState.Faulted;
        error.Data["OutputOffConfirmed"] = _outputOff;
    }

    /// <summary>具体通道直接校验设备支持的模式和已确认的参数限制。</summary>
    protected virtual void ValidateConfiguration(SmuConfiguration configuration) { }

    protected abstract void StartCore(SmuConfiguration configuration);
    protected abstract SmuResult ReadCore(SmuConfiguration configuration);
    protected abstract void StopCore(SmuConfiguration configuration);
}
