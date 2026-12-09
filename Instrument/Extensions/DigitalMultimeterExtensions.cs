using BarChip.Hardware.Core.Interfaces;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>为 <see cref="IDigitalMultimeter"/> 与 <see cref="ITriggeredDigitizer"/> 提供异步测量、错误队列清理与外部触发采集扩展方法。</summary>
public static class DigitalMultimeterExtensions
{
    /// <summary>异步测量直流电压（V）。</summary>
    /// <param name="multimeter">数字万用表驱动实例。</param>
    /// <param name="range">固定电压量程（V），null 表示自动量程。</param>
    /// <param name="nplc">工频周期积分时间，null 沿用设备设置。</param>
    /// <param name="options">本次测量的超时、取消与响应上限控制。</param>
    public static Task<Measurement> MeasureDcVoltageAsync(
        this IDigitalMultimeter multimeter,
        double? range = null,
        double? nplc = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(multimeter);
        return Task.Run(() => multimeter.MeasureDcVoltage(range, nplc, options), options?.CancellationToken ?? default);
    }

    /// <summary>异步测量直流电流（A）。</summary>
    /// <param name="multimeter">数字万用表驱动实例。</param>
    /// <param name="range">固定电流量程（A），null 表示自动量程。</param>
    /// <param name="nplc">工频周期积分时间，null 沿用设备设置。</param>
    /// <param name="options">本次测量的超时、取消与响应上限控制。</param>
    public static Task<Measurement> MeasureDcCurrentAsync(
        this IDigitalMultimeter multimeter,
        double? range = null,
        double? nplc = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(multimeter);
        return Task.Run(() => multimeter.MeasureDcCurrent(range, nplc, options), options?.CancellationToken ?? default);
    }

    /// <summary>异步测量两线电阻（Ω）。</summary>
    /// <param name="multimeter">数字万用表驱动实例。</param>
    /// <param name="range">固定电阻量程（Ω），null 表示自动量程。</param>
    /// <param name="nplc">工频周期积分时间，null 沿用设备设置。</param>
    /// <param name="options">本次测量的超时、取消与响应上限控制。</param>
    public static Task<Measurement> MeasureResistanceAsync(
        this IDigitalMultimeter multimeter,
        double? range = null,
        double? nplc = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(multimeter);
        return Task.Run(() => multimeter.MeasureResistance(range, nplc, options), options?.CancellationToken ?? default);
    }

    /// <summary>异步测量四线电阻（Ω）。</summary>
    /// <param name="multimeter">数字万用表驱动实例。</param>
    /// <param name="range">固定电阻量程（Ω），null 表示自动量程。</param>
    /// <param name="nplc">工频周期积分时间，null 沿用设备设置。</param>
    /// <param name="options">本次测量的超时、取消与响应上限控制。</param>
    public static Task<Measurement> MeasureFourWireResistanceAsync(
        this IDigitalMultimeter multimeter,
        double? range = null,
        double? nplc = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(multimeter);
        return Task.Run(() => multimeter.MeasureFourWireResistance(range, nplc, options), options?.CancellationToken ?? default);
    }

    /// <summary>异步获取并弹出 SCPI 错误队列中的下一条错误。</summary>
    /// <param name="multimeter">数字万用表驱动实例。</param>
    /// <param name="options">本次查询的超时、取消与响应上限控制。</param>
    public static Task<InstrumentError> GetNextErrorAsync(
        this IDigitalMultimeter multimeter,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(multimeter);
        return Task.Run(() => multimeter.GetNextError(options), options?.CancellationToken ?? default);
    }

    /// <summary>清空仪器 SCPI 错误队列与状态寄存器（发送 <c>*CLS</c>）。</summary>
    /// <param name="multimeter">数字万用表驱动实例。</param>
    /// <param name="options">本次操作的超时与取消控制。</param>
    public static Task ClearErrorsAsync(
        this IDigitalMultimeter multimeter,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(multimeter);
        return multimeter.ClearStatusAsync(options);
    }

    /// <summary>异步执行硬件触发数字化采集：武装并等待触发源完成后读回全部对齐样本。</summary>
    /// <typeparam name="TResult">触发源回调返回值类型。</typeparam>
    /// <param name="digitizer">支持外部触发的数字化万用表实例。</param>
    /// <param name="settings">外部触发线、采样率、量程与每触发样本数设置。</param>
    /// <param name="triggerCount">期望接收到的触发边沿总数。</param>
    /// <param name="runTriggerSource">在 DMM 进入 <c>WAITING</c> 后运行的触发源动作（接收剩余操作预算）。</param>
    /// <param name="options">整次同步采集的总超时、取消与响应上限配置。</param>
    /// <returns>包含触发源返回值与 DMM 采样序列的元组。</returns>
    public static Task<(TResult SourceResult, IReadOnlyList<DmmTriggeredSample> Samples)> CaptureTriggeredAsync<TResult>(
        this ITriggeredDigitizer digitizer,
        DmmTriggerSettings settings,
        int triggerCount,
        Func<CommandOptions, TResult> runTriggerSource,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(digitizer);
        return Task.Run(
            () => digitizer.CaptureTriggered(settings, triggerCount, runTriggerSource, options),
            options?.CancellationToken ?? default);
    }
}
