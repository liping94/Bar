using BarChip.Hardware.Core.Interfaces;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>源表（SMU）整机驱动契约，统一管理通道集合、会话生命周期、重连、日志跟踪与整机急停关断。</summary>
/// <remarks>独立调用方使用 <see cref="SourceMeterFactory"/> 或具体驱动构造函数创建实例后自行管理连接；BarChip 生产流程通过设备租约借用连接。</remarks>
public interface ISourceMeter : IInstrument, IAsyncDisposable
{
    /// <summary>当前源表型号支持的通道数、连接方式与源测能力描述。</summary>
    SourceMeterCapabilities Capabilities { get; }

    /// <summary>当前实例使用的物理通信接口类型（由构造时传入的连接配置决定）。</summary>
    InstrumentConnectionMode ConnectionMode { get; }

    /// <summary>核对设备身份成功后的完整 <c>*IDN?</c> 响应；连接断开或尚未初始化时为 null。</summary>
    string? Identity { get; }

    /// <summary>当前底层通信连接状态。</summary>
    CommunicationState ConnectionState { get; }

    /// <summary>当底层通信连接状态发生变化（打开、关闭、故障或释放）时触发。</summary>
    event EventHandler<CommunicationStateChanged>? ConnectionStateChanged;

    /// <summary>可选的命令收发日志跟踪回调，用于调试 TSP/SCPI 指令与耗时。</summary>
    Action<InstrumentTraceEvent>? TraceHandler { get; set; }

    /// <summary>驱动实际创建的物理通道数量。</summary>
    int ChannelCount { get; }

    /// <summary>获取驱动已接入的全部通道，按物理通道号升序排列。</summary>
    IReadOnlyCollection<ISmuChannel> Channels { get; }

    /// <summary>按从 1 开始的物理通道号获取驱动通道。</summary>
    /// <param name="physicalNumber">物理通道号（例如 2602B 的 1 对应 A，2 对应 B）。</param>
    /// <returns>匹配的通道实例。</returns>
    /// <exception cref="KeyNotFoundException">未定义指定编号的通道。</exception>
    ISmuChannel Channel(int physicalNumber);

    /// <summary>按通道逻辑名称获取驱动通道（忽略大小写）。</summary>
    /// <param name="name">通道逻辑名称，例如 <c>a</c>、<c>b</c> 或普赛斯的 <c>1</c>~<c>4</c>。</param>
    /// <returns>匹配的通道实例。</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> 为空白。</exception>
    /// <exception cref="KeyNotFoundException">未定义指定名称的通道。</exception>
    ISmuChannel Channel(string name);

    /// <summary>异步打开源表物理通信连接（不发送设备指令）。</summary>
    Task OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>异步关闭源表物理通信连接。</summary>
    Task CloseAsync(CancellationToken cancellationToken = default);

    /// <summary>在故障或断线后，按原配置重建底层通道并重新打开连接。</summary>
    /// <remarks>若当前仍有通道正在运行输出，或连接由外部宿主托管借用，将分别抛出 <see cref="InvalidOperationException"/> 或 <see cref="NotSupportedException"/>。</remarks>
    Task ReconnectAsync(CancellationToken cancellationToken = default);

    /// <summary>查询 <c>*IDN?</c> 并核对设备型号身份。同一连接已初始化后可幂等重复调用。</summary>
    /// <param name="options">初始化的超时、取消令牌和响应大小上限。</param>
    Task InitializeAsync(CommandOptions? options = null);

    /// <summary>校验无通道处于运行输出状态后，向仪器发送 <c>*RST</c> 复位指令。</summary>
    /// <param name="options">复位的超时、取消令牌和响应大小上限。</param>
    Task ResetAsync(CommandOptions? options = null);

    /// <summary>向仪器发送 <c>*CLS</c> 清除状态寄存器与错误队列。</summary>
    /// <param name="options">清除状态操作的超时、取消令牌和响应大小上限。</param>
    Task ClearStatusAsync(CommandOptions? options = null);

    /// <summary>当前底层传输是否支持硬件带外清除（Device Clear）。</summary>
    bool SupportsDeviceClear { get; }

    /// <summary>执行底层带外设备清除（例如 VISA viClear）并清空本机残留接收缓冲。</summary>
    /// <param name="options">清除操作的超时与取消配置。</param>
    Task ClearDeviceAsync(CommandOptions? options = null);

    /// <summary>立即尝试关断本源表当前会话中全部已启用的通道输出并查询确认。</summary>
    void DisableAllOutputs();
}
