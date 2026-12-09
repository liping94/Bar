using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>Keithley DMM7512 双模块数字万用表宿主，同时管理两个独立采集模块的通信生命周期。</summary>
public sealed class KeithleyDmm7512 : IDisposable, IAsyncDisposable
{
    private bool _disposed;
    private Action<InstrumentTraceEvent>? _traceHandler;

    /// <summary>使用两个独立模块的通信配置创建 DMM7512。</summary>
    /// <param name="module1Options">第一个模块的仪器配置。</param>
    /// <param name="module2Options">第二个模块的仪器配置。</param>
    public KeithleyDmm7512(InstrumentOption module1Options, InstrumentOption module2Options)
    {
        Module1 = new KeithleyDmm7512Module(module1Options, "module1");
        try { Module2 = new KeithleyDmm7512Module(module2Options, "module2"); }
        catch
        {
            // 第二份配置无效时也释放第一模块的通信对象。
            Module1.Dispose();
            throw;
        }
    }

    /// <summary>获取第一个独立 DMM 模块的点测及触发采集能力。</summary>
    public ITriggeredDigitizer Module1 { get; }

    /// <summary>获取第二个独立 DMM 模块的点测及触发采集能力。</summary>
    public ITriggeredDigitizer Module2 { get; }

    /// <summary>仅当两个模块均已连接时返回 true。</summary>
    public bool IsConnected => Module1.IsConnected && Module2.IsConnected;

    /// <summary>同时绑定两个模块的 SCPI 命令收发日志回调。</summary>
    public Action<InstrumentTraceEvent>? TraceHandler
    {
        get => _traceHandler;
        set
        {
            _traceHandler = value;
            Module1.TraceHandler = value;
            Module2.TraceHandler = value;
        }
    }

    /// <summary>打开两个模块的通信连接；若模块 2 打开失败则关闭模块 1。</summary>
    public void Open()
    {
        ThrowIfDisposed();
        Module1.Open();
        try
        {
            Module2.Open();
        }
        catch
        {
            Module1.Close();
            throw;
        }
    }

    /// <summary>异步打开两个模块的通信连接。</summary>
    public Task OpenAsync(CancellationToken cancellationToken = default)
        => Task.Run(Open, cancellationToken);

    /// <summary>并发初始化并核对两个模块的设备身份。</summary>
    public Task InitializeAsync(CommandOptions? options = null)
    {
        ThrowIfDisposed();
        return Task.WhenAll(Module1.InitializeAsync(options), Module2.InitializeAsync(options));
    }

    /// <summary>异步重建并重新打开两个模块的通信连接。</summary>
    public async Task ReconnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await Module1.ReconnectAsync(cancellationToken).ConfigureAwait(false);
        await Module2.ReconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>关闭两个模块的通信连接。</summary>
    public void Close()
    {
        if (_disposed) return;
        try { Module2.Close(); }
        finally { Module1.Close(); }
    }

    /// <summary>异步关闭两个模块的通信连接。</summary>
    public Task CloseAsync(CancellationToken cancellationToken = default)
        => Task.Run(Close, cancellationToken);

    /// <summary>释放两个模块的通信资源。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        try { Module2.Dispose(); }
        finally
        {
            Module1.Dispose();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(KeithleyDmm7512));
    }
}
