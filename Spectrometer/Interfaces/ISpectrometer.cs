using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Models;

namespace Spectrometer.Interfaces;

/// <summary>光谱仪功能契约。连接生命周期由独立调用者或硬件运行时管理。</summary>
public interface ISpectrometer : IInstrument
{
    /// <summary>初始化成功后的完整设备身份响应。</summary>
    string? Identity { get; }

    /// <summary>初始化当前连接的协议并核对实际型号，可重复调用。</summary>
    Task InitializeAsync(CommandOptions? options = null);

    /// <summary>设置波长扫描参数，null 字段沿用仪器当前设置。</summary>
    Task ConfigureAsync(SpectrumSweepSettings settings, CommandOptions? options = null);

    /// <summary>在同一事务中配置、执行一次波长扫描并读取曲线和分析结果。</summary>
    Task<SpectrumMeasurement> SweepAsync(SpectrumSweepSettings settings, CommandOptions? options = null);

    /// <summary>读取当前 A 轨迹，波长单位 nm，功率单位 dBm。</summary>
    Task<SpectrumTrace> ReadSpectrumAsync(CommandOptions? options = null);

    /// <summary>按指定条件分析当前 A 轨迹，返回设备结果，不触发新扫描。</summary>
    Task<SpectrumAnalysisResult> ReadAnalysisAsync(SpectrumAnalysisSettings settings, CommandOptions? options = null);
}
