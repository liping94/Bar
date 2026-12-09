using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>统一光谱采集事务、初始化、波长扫描等待及重连生命周期。型号协议由具体驱动实现。</summary>
/// <remarks>基类管理会话锁、初始化和轮询。型号驱动在会话事务内执行设备命令，参数校验在进入事务前完成。</remarks>
public abstract class SpectrometerBase : InstrumentBase, ISpectrometer
{
    private string? _identity;
    private TimeSpan _sweepPollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>按连接配置构造光谱仪驱动。调用方通过 Open 或 OpenAsync 打开连接。</summary>
    /// <param name="options">仪器连接方式及对应的地址参数。</param>
    protected SpectrometerBase(InstrumentOption options) : base(options)
        => ConnectionMode = options.ConnectionMode;

    /// <inheritdoc />
    public InstrumentConnectionMode ConnectionMode { get; }

    /// <inheritdoc />
    public abstract SpectrometerCapabilities Capabilities { get; }

    /// <inheritdoc />
    public string? Identity => IsConnected ? Volatile.Read(ref _identity) : null;

    /// <summary>由身份响应提取并核对后的型号，供系列驱动选择协议差异。</summary>
    protected string ModelName { get; private set; } = "";

    /// <inheritdoc />
    public TimeSpan SweepPollInterval
    {
        get => _sweepPollInterval;
        set
        {
            if (value <= TimeSpan.Zero || value > TimeSpan.FromSeconds(10))
                throw new ArgumentOutOfRangeException(nameof(value), "扫描轮询间隔必须大于 0 且不超过 10 秒。");
            _sweepPollInterval = value;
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
        => InSessionAsync(() => 0, options);

    /// <inheritdoc />
    public Task ResetAsync(CommandOptions? options = null)
        => InSessionAsync(() =>
        {
            Execute("*RST");
            InitializeProtocolCore();
            return 0;
        }, options);

    /// <inheritdoc />
    public Task ClearStatusAsync(CommandOptions? options = null)
        => InSessionAsync(() => { Execute("*CLS"); return 0; }, options);

    /// <inheritdoc />
    public Task ConfigureAsync(SpectrumSweepSettings settings, CommandOptions? options = null)
    {
        ValidateSettings(settings);
        return InSessionAsync(() => { ConfigureCore(settings); return 0; }, options);
    }

    /// <inheritdoc />
    public Task<SpectrumMeasurement> SweepAsync(SpectrumSweepSettings settings, CommandOptions? options = null)
    {
        ValidateSettings(settings);
        // 从进入事务开始计时，等待会话锁、初始化、配置、扫描与读回共用一个超时预算。
        var sweepOptions = WithDefaultSweepTimeout(options);
        return InSessionAsync(() =>
        {
            ConfigureCore(settings);
            var sweepCompleted = false;
            try
            {
                StartSweepCore();
                WaitForSweepCompleteCore(sweepOptions);
                sweepCompleted = true;
                // 轨迹和分析在同一把会话锁下读取，确保使用本次扫描的 A 轨迹。
                var trace = ReadSpectrumCore();
                var analysis = settings.Analysis is null ? null : ReadAnalysisCore(settings.Analysis);
                CheckOperation();
                return new SpectrumMeasurement(trace, analysis);
            }
            catch (OperationCanceledException error) when (!sweepCompleted)
            {
                // 扫描是否结束无法确认时，使当前会话失效，避免下次租用读到旧轨迹。
                if (Communication.IsConnected) Communication.Fault(error);
                throw;
            }
        }, sweepOptions);
    }

    /// <inheritdoc />
    public Task StartSweepAsync(CommandOptions? options = null)
        => InSessionAsync(() => { StartSweepCore(); return 0; }, options);

    /// <inheritdoc />
    public Task<bool> IsSweepCompleteAsync(CommandOptions? options = null)
        => InSessionAsync(IsSweepCompleteCore, options);

    /// <inheritdoc />
    public Task WaitForSweepCompleteAsync(CommandOptions? options = null)
    {
        var sweepOptions = WithDefaultSweepTimeout(options);
        return InSessionAsync(() =>
        {
            WaitForSweepCompleteCore(sweepOptions);
            return 0;
        }, sweepOptions);
    }

    /// <inheritdoc />
    public Task<SpectrumTrace> ReadSpectrumAsync(CommandOptions? options = null)
        => InSessionAsync(ReadSpectrumCore, options);

    /// <inheritdoc />
    public Task<SpectrumAnalysisResult> ReadAnalysisAsync(SpectrumAnalysisSettings settings, CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        ValidateAnalysis(settings);
        return InSessionAsync(() =>
        {
            ConfigureAnalysisCore(settings);
            return ReadAnalysisCore(settings);
        }, options);
    }

    private static CommandOptions WithDefaultSweepTimeout(CommandOptions? options)
        => (options ?? new CommandOptions()) with
        {
            Timeout = options?.Timeout ?? TimeSpan.FromSeconds(60)
        };

    private void WaitForSweepCompleteCore(CommandOptions sweepOptions)
    {
        var sweepCompleted = false;
        try
        {
            var interval = SweepPollInterval;
            // 各型号报告扫描完成的方式不同。重新查询前按轮询间隔等待，取消可提前唤醒等待。
            while (!IsSweepCompleteCore())
            {
                CheckOperation();
                if (sweepOptions.CancellationToken.WaitHandle.WaitOne(interval))
                    sweepOptions.CancellationToken.ThrowIfCancellationRequested();
            }
            sweepCompleted = true;
        }
        catch (OperationCanceledException error) when (!sweepCompleted)
        {
            if (Communication.IsConnected) Communication.Fault(error);
            throw;
        }
    }

    /// <summary>在线程池执行同步设备 I/O，并让初始化和本次操作共用同一个会话事务。</summary>
    private Task<T> InSessionAsync<T>(Func<T> action, CommandOptions? options)
        => Task.Run(() => Transaction(() =>
        {
            EnsureInitializedCore();
            var result = action();
            CheckOperation();
            return result;
        }, options), options?.CancellationToken ?? default);

    /// <summary>同一连接首次操作时完成握手、身份核对及格式初始化。全部成功后才发布设备身份。</summary>
    private void EnsureInitializedCore()
    {
        if (_identity is not null) return;
        try
        {
            PrepareSessionCore();
            var identity = Query("*IDN?").Trim();
            var fields = identity.Split(',');
            var model = fields.Length >= 2 ? fields[1].Trim() : identity;
            ValidateIdentity(model);
            ModelName = model;
            InitializeProtocolCore();
            Volatile.Write(ref _identity, identity);
        }
        catch (OperationCanceledException error) when (Communication.IsConnected)
        {
            // 取消时可能已经完成握手的一部分，重用连接会让下一次初始化失去同步。
            Communication.Fault(error);
            throw;
        }
    }

    /// <summary>依次校验共用参数、型号特有的扫描选项和可选的分析设置。</summary>
    private void ValidateSettings(SpectrumSweepSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        ValidateModelSettings(settings);
        if (settings.Analysis is not null) ValidateAnalysis(settings.Analysis);
    }

    /// <summary>关闭连接并清除设备身份，使下次连接后的首次操作重新初始化。</summary>
    public override void Close()
    {
        lock (SessionSync)
        {
            try { base.Close(); }
            finally
            {
                if (!IsConnected) { _identity = null; ModelName = ""; }
            }
        }
    }

    /// <summary>重建底层连接并清除设备身份，使重连后的首次操作重新完成握手与格式初始化。</summary>
    public override void Reconnect()
    {
        lock (SessionSync)
        {
            try { base.Reconnect(); }
            finally
            {
                _identity = null;
                ModelName = "";
            }
        }
    }

    /// <summary>释放连接资源并清除本会话缓存的设备身份。</summary>
    public override void Dispose()
    {
        lock (SessionSync)
        {
            try { base.Dispose(); }
            finally { _identity = null; ModelName = ""; }
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    /// <summary>在读取设备身份前执行型号需要的会话握手。默认可以直接查询身份。</summary>
    protected virtual void PrepareSessionCore() { }
    /// <summary>核对身份响应中的型号字段是否属于该驱动支持的系列。</summary>
    /// <param name="model">从设备身份响应提取的型号。</param>
    protected abstract void ValidateIdentity(string model);
    /// <summary>身份确认后设置轨迹的读写模式、输出格式和测量单位。</summary>
    protected abstract void InitializeProtocolCore();
    /// <summary>检查型号支持的扫描选项、档位和数值范围。此步骤只检查参数。</summary>
    /// <param name="settings">已通过通用校验的扫描参数。</param>
    protected abstract void ValidateModelSettings(SpectrumSweepSettings settings);
    /// <summary>检查型号支持的分析选项及数值范围。此步骤只检查参数。</summary>
    /// <param name="settings">已通过通用校验的分析参数。</param>
    protected abstract void ValidateAnalysis(SpectrumAnalysisSettings settings);
    /// <summary>将扫描和可选的分析设置转换为设备命令并写入仪器。</summary>
    /// <param name="settings">已校验的扫描参数。字段为 null 时沿用仪器设置。</param>
    protected abstract void ConfigureCore(SpectrumSweepSettings settings);
    /// <summary>在仪器上选择分析模式并写入已提供的分析参数。</summary>
    /// <param name="settings">已校验的分析参数。</param>
    protected abstract void ConfigureAnalysisCore(SpectrumAnalysisSettings settings);
    /// <summary>设置单次扫描所需的轨迹状态并启动扫描。等待完成由基类负责。</summary>
    protected abstract void StartSweepCore();
    /// <summary>查询本次扫描是否已结束，供基类轮询调用。</summary>
    /// <returns>仪器报告扫描结束时为 true。</returns>
    protected abstract bool IsSweepCompleteCore();
    /// <summary>读取并验证当前 A 轨迹，将波长和功率分别统一为 nm 和 dBm。</summary>
    protected abstract SpectrumTrace ReadSpectrumCore();
    /// <summary>分析当前 A 轨迹并将设备响应映射为分析指标。</summary>
    /// <param name="settings">已应用于设备的分析参数，包含解析时使用的分析模式。</param>
    protected abstract SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings);
}
