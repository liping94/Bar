using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>统一光谱采集事务、初始化和波长扫描等待。型号协议由具体驱动实现。</summary>
/// <remarks>带 Core 后缀的受保护方法由基类在会话事务中调用，用于执行型号相关的设备操作。</remarks>
public abstract class SpectrometerBase : InstrumentBase, ISpectrometer
{
    private string? _identity;

    protected SpectrometerBase(InstrumentOption options) : base(options)
        => ConnectionMode = options.ConnectionMode;

    protected InstrumentConnectionMode ConnectionMode { get; }
    public string? Identity => IsConnected ? Volatile.Read(ref _identity) : null;
    protected string ModelName { get; private set; } = "";

    public Task InitializeAsync(CommandOptions? options = null)
        => InSessionAsync(() => 0, options);

    public Task ConfigureAsync(SpectrumSweepSettings settings, CommandOptions? options = null)
    {
        ValidateSettings(settings);
        return InSessionAsync(() => { ConfigureCore(settings); return 0; }, options);
    }

    public Task<SpectrumMeasurement> SweepAsync(SpectrumSweepSettings settings, CommandOptions? options = null)
    {
        ValidateSettings(settings);
        // 总预算包括配置、扫描、轮询及整条轨迹读取，调用方可按工艺覆盖。
        var sweepOptions = (options ?? new CommandOptions()) with
        {
            Timeout = options?.Timeout ?? TimeSpan.FromSeconds(60)
        };
        return InSessionAsync(() =>
        {
            ConfigureCore(settings);
            var sweepCompleted = false;
            try
            {
                StartSweepCore();
                while (!IsSweepCompleteCore())
                {
                    CheckOperation();
                    if (sweepOptions.CancellationToken.WaitHandle.WaitOne(100))
                        sweepOptions.CancellationToken.ThrowIfCancellationRequested();
                }
                sweepCompleted = true;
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

    public Task<SpectrumTrace> ReadSpectrumAsync(CommandOptions? options = null)
        => InSessionAsync(ReadSpectrumCore, options);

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

    private Task<T> InSessionAsync<T>(Func<T> action, CommandOptions? options)
        => Task.Run(() => Transaction(() =>
        {
            EnsureInitializedCore();
            var result = action();
            CheckOperation();
            return result;
        }, options), options?.CancellationToken ?? default);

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

    private void ValidateSettings(SpectrumSweepSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        ValidateModelSettings(settings);
        if (settings.Analysis is not null) ValidateAnalysis(settings.Analysis);
    }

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

    public override void Dispose()
    {
        lock (SessionSync)
        {
            try { base.Dispose(); }
            finally { _identity = null; ModelName = ""; }
        }
    }

    protected virtual void PrepareSessionCore() { }
    protected abstract void ValidateIdentity(string model);
    protected abstract void InitializeProtocolCore();
    protected abstract void ValidateModelSettings(SpectrumSweepSettings settings);
    protected abstract void ValidateAnalysis(SpectrumAnalysisSettings settings);
    protected abstract void ConfigureCore(SpectrumSweepSettings settings);
    protected abstract void ConfigureAnalysisCore(SpectrumAnalysisSettings settings);
    protected abstract void StartSweepCore();
    protected abstract bool IsSweepCompleteCore();
    protected abstract SpectrumTrace ReadSpectrumCore();
    protected abstract SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings);
}
