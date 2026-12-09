using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Models;

namespace Spectrometer.Interfaces;

/// <summary>提供波长扫描、A 轨迹读取、光谱分析及会话生命周期管理。</summary>
/// <remarks>操作使用已打开的连接。独立调用者管理连接生命周期，工位 Action 通过设备租约复用连接。</remarks>
public interface ISpectrometer : IInstrument, IAsyncDisposable
{
    /// <summary>当前驱动所支持的参数档位与通信能力描述。</summary>
    SpectrometerCapabilities Capabilities { get; }

    /// <summary>当前实例使用的物理通信接口类型（由构造时传入的连接配置决定）。</summary>
    InstrumentConnectionMode ConnectionMode { get; }

    /// <summary>初始化成功后的完整设备身份响应。连接断开或尚未初始化时为 null。</summary>
    string? Identity { get; }

    /// <summary>当前底层通信连接状态。</summary>
    CommunicationState ConnectionState { get; }

    /// <summary>当底层通信连接状态发生变化时触发。</summary>
    event EventHandler<CommunicationStateChanged>? ConnectionStateChanged;

    /// <summary>可选的 SCPI 命令收发日志跟踪回调。</summary>
    Action<InstrumentTraceEvent>? TraceHandler { get; set; }

    /// <summary>扫描完成状态的轮询间隔。默认 100 毫秒。</summary>
    TimeSpan SweepPollInterval { get; set; }

    /// <summary>异步打开仪器通信连接。</summary>
    Task OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>异步关闭仪器通信连接。</summary>
    Task CloseAsync(CancellationToken cancellationToken = default);

    /// <summary>在故障或断线后，按原配置重建底层通道并重新建立连接。</summary>
    /// <remarks>若连接由外部宿主托管借用，重连操作会抛出 <see cref="NotSupportedException"/>。</remarks>
    Task ReconnectAsync(CancellationToken cancellationToken = default);

    /// <summary>准备当前会话、核对设备型号并初始化输出格式。已初始化的会话可重复调用。</summary>
    /// <param name="options">初始化的超时、取消令牌和响应大小上限。省略时使用默认值。</param>
    Task InitializeAsync(CommandOptions? options = null);

    /// <summary>向仪器发送 <c>*RST</c> 复位指令，并在复位后重新恢复驱动所需的数据格式设置。</summary>
    /// <param name="options">复位及恢复协议格式的超时、取消令牌和响应大小上限。</param>
    Task ResetAsync(CommandOptions? options = null);

    /// <summary>向仪器发送 <c>*CLS</c> 清除状态和错误队列。</summary>
    /// <param name="options">清除状态操作的超时、取消令牌和响应大小上限。</param>
    Task ClearStatusAsync(CommandOptions? options = null);

    /// <summary>写入扫描参数，省略的可选字段沿用仪器当前设置。需要扫描时调用 <see cref="SweepAsync"/> 或 <see cref="StartSweepAsync"/>。</summary>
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

    /// <summary>仅设置单次扫描状态并启动扫描（非阻塞），适用于需要在扫描期间并发控制外部器件的场景。</summary>
    /// <param name="options">启动扫描操作的超时、取消令牌和响应大小上限。</param>
    Task StartSweepAsync(CommandOptions? options = null);

    /// <summary>查询当前单次扫描是否已经结束。</summary>
    /// <param name="options">查询操作的超时、取消令牌和响应大小上限。</param>
    /// <returns>仪器报告扫描已结束时返回 true，仍在扫描中返回 false。</returns>
    Task<bool> IsSweepCompleteAsync(CommandOptions? options = null);

    /// <summary>阻塞等待已启动的扫描结束。若等待期间被取消，会将当前连接标记为失效。</summary>
    /// <param name="options">等待阶段的超时、取消令牌和响应大小上限。默认超时为 60 秒。</param>
    Task WaitForSweepCompleteAsync(CommandOptions? options = null);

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
