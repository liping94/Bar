using BarChip.Hardware.Core.Interfaces;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>数字万用表的基础直流测量、会话生命周期与状态管理能力。</summary>
public interface IDigitalMultimeter : IInstrument, IAsyncDisposable
{
    /// <summary>当前数字万用表型号的能力描述。</summary>
    DigitalMultimeterCapabilities Capabilities { get; }

    /// <summary>当前实例使用的物理通信接口类型（由构造时传入的连接配置决定）。</summary>
    InstrumentConnectionMode ConnectionMode { get; }

    /// <summary>核对设备身份成功后的完整 <c>*IDN?</c> 响应；连接断开或尚未初始化时为 null。</summary>
    string? Identity { get; }

    /// <summary>当前底层通信连接状态。</summary>
    CommunicationState ConnectionState { get; }

    /// <summary>当底层通信连接状态发生变化时触发。</summary>
    event EventHandler<CommunicationStateChanged>? ConnectionStateChanged;

    /// <summary>可选的 SCPI 命令收发日志跟踪回调。</summary>
    Action<InstrumentTraceEvent>? TraceHandler { get; set; }

    /// <summary>异步打开万用表通信连接。</summary>
    Task OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>异步关闭万用表通信连接。</summary>
    Task CloseAsync(CancellationToken cancellationToken = default);

    /// <summary>在故障或断线后，按原配置重建底层通道并重新打开连接。</summary>
    Task ReconnectAsync(CancellationToken cancellationToken = default);

    /// <summary>查询 <c>*IDN?</c> 并核对设备型号身份。同一连接已初始化后可幂等重复调用。</summary>
    /// <param name="options">初始化的超时、取消令牌和响应大小上限。</param>
    Task InitializeAsync(CommandOptions? options = null);

    /// <summary>向万用表发送 <c>*RST</c> 复位指令。</summary>
    /// <param name="options">复位的超时、取消令牌和响应大小上限。</param>
    Task ResetAsync(CommandOptions? options = null);

    /// <summary>向万用表发送 <c>*CLS</c> 清除状态寄存器与错误队列。</summary>
    /// <param name="options">清除状态操作的超时、取消令牌和响应大小上限。</param>
    Task ClearStatusAsync(CommandOptions? options = null);

    /// <summary>当前底层传输是否支持硬件带外清除（Device Clear）。</summary>
    bool SupportsDeviceClear { get; }

    /// <summary>执行底层带外设备清除（例如 VISA viClear）并清空本机残留接收缓冲。</summary>
    /// <param name="options">清除操作的超时与取消配置。</param>
    Task ClearDeviceAsync(CommandOptions? options = null);

    /// <summary>测量直流电压（V）。</summary>
    /// <param name="range">固定电压量程（V），省略时启用自动量程。</param>
    /// <param name="nplc">以工频电源周期为单位的积分时间，省略时沿用仪表设置。</param>
    /// <param name="options">本次测量事务的超时、取消与响应上限控制。</param>
    /// <returns>带有功能类型、数值与原始响应的测量结果。</returns>
    Measurement MeasureDcVoltage(double? range = null, double? nplc = null, CommandOptions? options = null);

    /// <summary>测量直流电流（A）。</summary>
    /// <param name="range">固定电流量程（A），省略时启用自动量程。</param>
    /// <param name="nplc">以工频电源周期为单位的积分时间，省略时沿用仪表设置。</param>
    /// <param name="options">本次测量事务的超时、取消与响应上限控制。</param>
    /// <returns>带有功能类型、数值与原始响应的测量结果。</returns>
    Measurement MeasureDcCurrent(double? range = null, double? nplc = null, CommandOptions? options = null);

    /// <summary>使用两线方式测量电阻（Ω）。</summary>
    /// <param name="range">固定电阻量程（Ω），省略时启用自动量程。</param>
    /// <param name="nplc">以工频电源周期为单位的积分时间，省略时沿用仪表设置。</param>
    /// <param name="options">本次测量事务的超时、取消与响应上限控制。</param>
    /// <returns>带有功能类型、数值与原始响应的测量结果。</returns>
    Measurement MeasureResistance(double? range = null, double? nplc = null, CommandOptions? options = null);

    /// <summary>使用四线方式测量电阻（Ω）。</summary>
    /// <param name="range">固定电阻量程（Ω），省略时启用自动量程。</param>
    /// <param name="nplc">以工频电源周期为单位的积分时间，省略时沿用仪表设置。</param>
    /// <param name="options">本次测量事务的超时、取消与响应上限控制。</param>
    /// <returns>带有功能类型、数值与原始响应的测量结果。</returns>
    Measurement MeasureFourWireResistance(double? range = null, double? nplc = null, CommandOptions? options = null);

    /// <summary>查询并弹出 SCPI 错误队列中的下一条错误。</summary>
    /// <param name="options">本次查询的超时、取消与响应上限控制。</param>
    /// <returns>错误码与错误说明（无错误时错误码为 0）。</returns>
    InstrumentError GetNextError(CommandOptions? options = null);
}
