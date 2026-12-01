using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// Keithley DMM7512 双模块数字万用表。
/// </summary>
public sealed class KeithleyDmm7512 : IDisposable
{
    private bool _disposed;

    /// <summary>
    /// 使用两个独立模块的通信配置创建 DMM7512。
    /// </summary>
    /// <param name="module1Options">第一个模块的仪器配置。</param>
    /// <param name="module2Options">第二个模块的仪器配置。</param>
    public KeithleyDmm7512(InstrumentOption module1Options, InstrumentOption module2Options)
    {
        Module1 = new Dmm7512Module(module1Options, "module1");
        try { Module2 = new Dmm7512Module(module2Options, "module2"); }
        catch
        {
            // 第二份配置无效时也释放第一模块的通信对象。
            Module1.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 获取第一个 DMM 模块。
    /// </summary>
    public IDigitalMultimeter Module1 { get; }

    /// <summary>
    /// 获取第二个 DMM 模块。
    /// </summary>
    public IDigitalMultimeter Module2 { get; }

    /// <summary>
    /// 仅当两个模块均已连接时返回 true。
    /// </summary>
    public bool IsConnected => Module1.IsConnected && Module2.IsConnected;

    /// <summary>
    /// 打开两个模块的通信连接。
    /// </summary>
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

    /// <summary>
    /// 关闭两个模块的通信连接。
    /// </summary>
    public void Close()
    {
        if (_disposed)
            return;

        try
        {
            Module2.Close();
        }
        finally
        {
            Module1.Close();
        }
    }

    /// <summary>
    /// 释放两个模块的通信资源。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        try
        {
            Module2.Dispose();
        }
        finally
        {
            Module1.Dispose();
            _disposed = true;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// 检查实例是否已释放。
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(KeithleyDmm7512));
    }

    private sealed class Dmm7512Module : ScpiDigitalMultimeter
    {
        /// <summary>
        /// 初始化 Dmm7512Module 实例。
        /// </summary>
        /// <param name="options">配置选项。</param>
        /// <param name="measurementSource">测量来源。</param>
        public Dmm7512Module(InstrumentOption options, string measurementSource)
            : base(options, measurementSource)
        {
        }

    }
}
