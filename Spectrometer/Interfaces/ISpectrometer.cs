using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Models;

namespace Spectrometer.Interfaces;

/// <summary>提供波长扫描、A 轨迹读取和光谱分析。</summary>
/// <remarks>操作使用已打开的连接。独立调用者管理连接生命周期，工位 Action 通过设备租约复用连接。</remarks>
public interface ISpectrometer : IInstrument
{
    /// <summary>初始化成功后的完整设备身份响应。连接断开或尚未初始化时为 null。</summary>
    string? Identity { get; }

    /// <summary>准备当前会话、核对设备型号并初始化输出格式。已初始化的会话可重复调用。</summary>
    /// <param name="options">初始化的超时、取消令牌和响应大小上限。省略时使用默认值。</param>
    Task InitializeAsync(CommandOptions? options = null);

    /// <summary>写入扫描参数，省略的可选字段沿用仪器当前设置。需要扫描时调用 <see cref="SweepAsync"/>。</summary>
    /// <param name="settings">扫描范围、分辨率及可选的分析设置。</param>
    /// <param name="options">配置操作的超时、取消令牌和响应大小上限。</param>
    /// <exception cref="ArgumentException">扫描或分析参数无效。</exception>
    /// <exception cref="NotSupportedException">当前型号不支持所给的参数。</exception>
    Task ConfigureAsync(SpectrumSweepSettings settings, CommandOptions? options = null);

    /// <summary>在同一会话事务中写入配置、执行一次扫描、等待完成并读取 A 轨迹及可选的分析结果。</summary>
    /// <param name="settings">本次扫描参数。将 <see cref="SpectrumSweepSettings.Analysis"/> 设为 null 可只读取曲线。</param>
    /// <param name="options">整个扫描事务的超时、取消令牌和响应大小上限。默认超时为 60 秒。</param>
    /// <returns>同次扫描的轨迹及可选的分析结果。</returns>
    /// <exception cref="OperationCanceledException">调用方取消操作。若已进入启动或等待扫描完成的阶段，会话将失效。</exception>
    Task<SpectrumMeasurement> SweepAsync(SpectrumSweepSettings settings, CommandOptions? options = null);

    /// <summary>读取仪器已有的 A 轨迹。只需要读取当前数据时可直接使用此方法。</summary>
    /// <param name="options">读取操作的超时、取消令牌和响应大小上限。</param>
    /// <returns>波长（nm）与功率（dBm）逐点对应的轨迹以及原始响应。</returns>
    Task<SpectrumTrace> ReadSpectrumAsync(CommandOptions? options = null);

    /// <summary>将分析设置写入仪器并分析既有的 A 轨迹。采集新轨迹由 <see cref="SweepAsync"/> 完成。</summary>
    /// <param name="settings">DFB 或 FP 分析模式及该模式使用的参数。</param>
    /// <param name="options">配置和读取分析的超时、取消令牌和响应大小上限。</param>
    /// <returns>换算后的可用指标，以及仪器的原始分析响应。</returns>
    Task<SpectrumAnalysisResult> ReadAnalysisAsync(SpectrumAnalysisSettings settings, CommandOptions? options = null);
}
