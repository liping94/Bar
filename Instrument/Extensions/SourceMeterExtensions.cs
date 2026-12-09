using BarChip.Hardware.Core.Interfaces;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>为 <see cref="ISourceMeter"/> 与 <see cref="ISmuChannel"/> 提供强类型通道获取、安全加电测量自动关断与异步调用扩展方法。</summary>
/// <remarks>
/// 设计说明：
/// <list type="bullet">
/// <item>独立调用方常需执行“加直流偏置 → 采样 I/V → 异常或完成后确保关断输出”，直接手工调用 <c>EnableOutput</c>/<c>DisableOutput</c> 极易在异常路径漏关输出而损伤器件。</item>
/// <item>本扩展类内置 <c>try / finally</c> 关断保护：正常完成或抛出业务/通信异常时均会自动尝试关断输出并保留主异常与关断确认状态（<see cref="ISmuOutputChannel.IsOutputOffConfirmed"/>）。</item>
/// </list>
/// </remarks>
public static class SourceMeterExtensions
{
    #region 强类型通道获取与整机安全收尾

    /// <summary>按从 1 开始的物理通道号获取并转换为指定的通道能力接口。</summary>
    /// <typeparam name="TCapability">期望的通道能力接口（例如 <see cref="IDcSourceChannel"/>、<see cref="ISmuSweepChannel"/>、<see cref="ISmuFastPulseChannel"/>）。</typeparam>
    /// <param name="sourceMeter">源表驱动实例。</param>
    /// <param name="physicalNumber">物理通道编号（从 1 开始）。</param>
    /// <returns>实现 <typeparamref name="TCapability"/> 的通道实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sourceMeter"/> 为 null。</exception>
    /// <exception cref="KeyNotFoundException">未定义指定编号的物理通道。</exception>
    /// <exception cref="NotSupportedException">该物理通道未实现指定的能力接口 <typeparamref name="TCapability"/>。</exception>
    public static TCapability GetChannel<TCapability>(this ISourceMeter sourceMeter, int physicalNumber)
        where TCapability : class, ISmuChannel
    {
        ArgumentNullException.ThrowIfNull(sourceMeter);
        var channel = sourceMeter.Channel(physicalNumber);
        return channel as TCapability
            ?? throw new NotSupportedException($"通道 {channel.Name}（#{physicalNumber}）不支持能力 {typeof(TCapability).Name}。");
    }

    /// <summary>按逻辑通道名称获取并转换为指定的通道能力接口（忽略大小写）。</summary>
    /// <typeparam name="TCapability">期望的通道能力接口。</typeparam>
    /// <param name="sourceMeter">源表驱动实例。</param>
    /// <param name="name">通道逻辑名称，例如 <c>a</c> 或 <c>b</c>。</param>
    /// <returns>实现 <typeparamref name="TCapability"/> 的通道实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sourceMeter"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> 为空白。</exception>
    /// <exception cref="KeyNotFoundException">未定义指定名称的通道。</exception>
    /// <exception cref="NotSupportedException">该通道未实现指定的能力接口 <typeparamref name="TCapability"/>。</exception>
    public static TCapability GetChannel<TCapability>(this ISourceMeter sourceMeter, string name)
        where TCapability : class, ISmuChannel
    {
        ArgumentNullException.ThrowIfNull(sourceMeter);
        var channel = sourceMeter.Channel(name);
        return channel as TCapability
            ?? throw new NotSupportedException($"通道 {channel.Name} 不支持能力 {typeof(TCapability).Name}。");
    }

    /// <summary>尝试按物理通道号获取指定能力接口；若通道不存在或不支持该能力则返回 false。</summary>
    /// <typeparam name="TCapability">期望的通道能力接口。</typeparam>
    /// <param name="sourceMeter">源表驱动实例。</param>
    /// <param name="physicalNumber">物理通道编号（从 1 开始）。</param>
    /// <param name="capability">成功时输出强类型通道接口，否则为 null。</param>
    /// <returns>存在且支持指定能力时返回 true，否则返回 false。</returns>
    public static bool TryGetChannel<TCapability>(
        this ISourceMeter sourceMeter,
        int physicalNumber,
        out TCapability? capability)
        where TCapability : class, ISmuChannel
    {
        ArgumentNullException.ThrowIfNull(sourceMeter);
        var matched = sourceMeter.Channels.FirstOrDefault(c => c.PhysicalNumber == physicalNumber);
        capability = matched as TCapability;
        return capability is not null;
    }

    /// <summary>尝试按逻辑通道名称获取指定能力接口；若通道不存在或不支持该能力则返回 false。</summary>
    /// <typeparam name="TCapability">期望的通道能力接口。</typeparam>
    /// <param name="sourceMeter">源表驱动实例。</param>
    /// <param name="name">通道逻辑名称。</param>
    /// <param name="capability">成功时输出强类型通道接口，否则为 null。</param>
    /// <returns>存在且支持指定能力时返回 true，否则返回 false。</returns>
    public static bool TryGetChannel<TCapability>(
        this ISourceMeter sourceMeter,
        string name,
        out TCapability? capability)
        where TCapability : class, ISmuChannel
    {
        ArgumentNullException.ThrowIfNull(sourceMeter);
        if (string.IsNullOrWhiteSpace(name))
        {
            capability = null;
            return false;
        }
        var trimmed = name.Trim();
        var matched = sourceMeter.Channels.FirstOrDefault(c =>
            string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        capability = matched as TCapability;
        return capability is not null;
    }

    /// <summary>异步立即尝试关断本源表当前会话中全部已启用的通道输出并查询确认。</summary>
    /// <param name="sourceMeter">源表驱动实例。</param>
    /// <param name="cancellationToken">调度取消令牌。</param>
    public static Task DisableAllOutputsAsync(
        this ISourceMeter sourceMeter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceMeter);
        return Task.Run(sourceMeter.DisableAllOutputs, cancellationToken);
    }

    #endregion

    #region 安全直流偏置测量（加电 -> 测量 -> 自动确认关断）

    /// <summary>施加指定直流偏置、执行单点 I/V 测量，并在返回或异常时自动确认关断通道输出。</summary>
    /// <remarks>
    /// 该通道须同时实现 <see cref="IDcSourceChannel"/> 与 <see cref="ISmuPointMeasurementChannel"/>。
    /// 若测量抛出异常且关断也失败，主异常优先向上抛出，并在主异常的 <c>Data["OutputShutdownError"]</c> 中附带关断异常。
    /// </remarks>
    /// <param name="channel">目标源表通道。</param>
    /// <param name="level">直流输出设定值：电流源单位 A，电压源单位 V。</param>
    /// <param name="source">源模式、保护限值（Compliance）、源量程与 2/4 线感测配置。</param>
    /// <param name="measurement">采样量程、NPLC 与采样前延时；省略时使用默认值。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>带有符号电流（A）与电压（V）的单点读数。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="channel"/> 或 <paramref name="source"/> 为 null。</exception>
    /// <exception cref="NotSupportedException">通道不同时支持直流输出与单点测量。</exception>
    public static SmuReading MeasureDc(
        this ISmuChannel channel,
        double level,
        SmuSourceSettings source,
        SmuMeasurementSettings? measurement = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(source);
        if (channel is not IDcSourceChannel output || channel is not ISmuPointMeasurementChannel meter)
            throw new NotSupportedException($"通道 {channel.Name} 需要同时支持直流输出和单点测量。");

        output.EnableOutput(level, source, cancellationToken);
        Exception? failure = null;
        try
        {
            return meter.Measure(measurement, new CommandOptions { CancellationToken = cancellationToken });
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            DisableOutputSafely(output, failure);
        }
    }

    /// <summary>异步执行安全直流偏置单点测量（加电 → 采样 → 自动确认关断）。</summary>
    /// <param name="channel">目标源表通道。</param>
    /// <param name="level">直流输出设定值（A 或 V）。</param>
    /// <param name="source">源配置。</param>
    /// <param name="measurement">测量配置，省略时使用默认值。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>单点 I/V 读数。</returns>
    public static Task<SmuReading> MeasureDcAsync(
        this ISmuChannel channel,
        double level,
        SmuSourceSettings source,
        SmuMeasurementSettings? measurement = null,
        CancellationToken cancellationToken = default)
        => Task.Run(() => channel.MeasureDc(level, source, measurement, cancellationToken), cancellationToken);

    /// <summary>按恒流模式加电、测出对应电压（V）并自动确认关断输出（常用于激光器 Vf / 正向压降测试）。</summary>
    /// <param name="channel">目标源表通道。</param>
    /// <param name="currentAmps">施加的直流电流（A）。</param>
    /// <param name="voltageLimitVolts">电压保护限值（Compliance，V），必须为有限正数。</param>
    /// <param name="senseMode">电压感测接线方式，默认两线感测；精准测 Vf 建议传入 <see cref="SmuSenseMode.FourWire"/>。</param>
    /// <param name="measurement">可选测量量程、NPLC 与采样延时配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>实测单点读数（其中 <see cref="SmuReading.VoltageVolts"/> 即目标电压）。</returns>
    public static SmuReading MeasureVoltageAtCurrent(
        this ISmuChannel channel,
        double currentAmps,
        double voltageLimitVolts,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        CancellationToken cancellationToken = default)
        => channel.MeasureDc(
            currentAmps,
            new SmuSourceSettings(SourceMode.Current, voltageLimitVolts) { SenseMode = senseMode },
            measurement,
            cancellationToken);

    /// <summary>异步按恒流模式加电、测出对应电压并自动确认关断输出。</summary>
    public static Task<SmuReading> MeasureVoltageAtCurrentAsync(
        this ISmuChannel channel,
        double currentAmps,
        double voltageLimitVolts,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        CancellationToken cancellationToken = default)
        => Task.Run(
            () => channel.MeasureVoltageAtCurrent(currentAmps, voltageLimitVolts, senseMode, measurement, cancellationToken),
            cancellationToken);

    /// <summary>按恒压模式施加直流偏置、测出电流（A）并自动确认关断输出（常用于暗电流、反向漏电流或 PD 光电流测试）。</summary>
    /// <param name="channel">目标源表通道。</param>
    /// <param name="voltageVolts">施加的直流电压（V，反向偏压可传负数）。</param>
    /// <param name="currentLimitAmps">电流保护限值（Compliance，A），必须为有限正数。</param>
    /// <param name="senseMode">感测接线方式，默认两线感测。</param>
    /// <param name="measurement">可选测量量程、NPLC 与采样延时配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>实测单点读数（其中 <see cref="SmuReading.CurrentAmps"/> 即目标电流）。</returns>
    public static SmuReading MeasureCurrentAtVoltage(
        this ISmuChannel channel,
        double voltageVolts,
        double currentLimitAmps,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        CancellationToken cancellationToken = default)
        => channel.MeasureDc(
            voltageVolts,
            new SmuSourceSettings(SourceMode.Voltage, currentLimitAmps) { SenseMode = senseMode },
            measurement,
            cancellationToken);

    /// <summary>异步按恒压模式施加直流偏置、测出电流并自动确认关断输出。</summary>
    public static Task<SmuReading> MeasureCurrentAtVoltageAsync(
        this ISmuChannel channel,
        double voltageVolts,
        double currentLimitAmps,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        CancellationToken cancellationToken = default)
        => Task.Run(
            () => channel.MeasureCurrentAtVoltage(voltageVolts, currentLimitAmps, senseMode, measurement, cancellationToken),
            cancellationToken);

    /// <summary>在保持直流输出期间执行自定义同步操作（例如联调万用表或光功率计），并在结束或异常时自动确认关断。</summary>
    /// <typeparam name="TResult">操作返回值类型。</typeparam>
    /// <param name="channel">直流输出通道。</param>
    /// <param name="level">输出电平设定值（A 或 V）。</param>
    /// <param name="source">源模式、保护限值与量程配置。</param>
    /// <param name="operation">加电成功后执行的业务操作。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>业务操作的返回值。</returns>
    public static TResult WithDcOutput<TResult>(
        this IDcSourceChannel channel,
        double level,
        SmuSourceSettings source,
        Func<TResult> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(operation);

        channel.EnableOutput(level, source, cancellationToken);
        Exception? failure = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return operation();
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            DisableOutputSafely(channel, failure);
        }
    }

    /// <summary>在保持直流输出期间异步执行自定义协作操作（例如配合光谱仪扫描），并在结束或异常时自动确认关断。</summary>
    /// <typeparam name="TResult">操作返回值类型。</typeparam>
    /// <param name="channel">直流输出通道。</param>
    /// <param name="level">输出电平设定值（A 或 V）。</param>
    /// <param name="source">源模式、保护限值与量程配置。</param>
    /// <param name="operation">加电成功后执行的异步操作。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>异步操作的返回值。</returns>
    public static async Task<TResult> WithDcOutputAsync<TResult>(
        this IDcSourceChannel channel,
        double level,
        SmuSourceSettings source,
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(operation);

        channel.EnableOutput(level, source, cancellationToken);
        Exception? failure = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await operation(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            DisableOutputSafely(channel, failure);
        }
    }

    #endregion

    #region 便捷扫描与异步包装

    /// <summary>按电流线性扫描（直流阶梯或常规脉冲），返回全部测点并在返回前确认关断输出。</summary>
    /// <param name="channel">支持常规扫描的源表通道。</param>
    /// <param name="startAmps">起始电流（A）。</param>
    /// <param name="endAmps">终止电流（A）。</param>
    /// <param name="pointCount">总扫描点数（包含起止端点，范围 2~1,000,000）。</param>
    /// <param name="pointInterval">逐点时间间隔（设置 <paramref name="pulseWidth"/> 时即为脉冲周期）。</param>
    /// <param name="voltageLimitVolts">电压保护限值（V）。</param>
    /// <param name="pulseWidth">可选脉冲宽度；null 表示直流阶梯扫描。</param>
    /// <param name="senseMode">感测方式，默认两线感测。</param>
    /// <param name="measurement">每点采样配置，null 使用默认。</param>
    /// <param name="trigger">可选数字触发同步配置。</param>
    /// <param name="options">总超时与取消配置。</param>
    /// <returns>按顺序排列的扫描设定值与 I/V 读数列表。</returns>
    public static IReadOnlyList<SmuSweepPoint> RunCurrentSweep(
        this ISmuSweepChannel channel,
        double startAmps,
        double endAmps,
        int pointCount,
        TimeSpan pointInterval,
        double voltageLimitVolts,
        TimeSpan? pulseWidth = null,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        SmuTriggerSettings? trigger = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return channel.RunSweep(new SmuSweepSettings(
            new SmuSourceSettings(SourceMode.Current, voltageLimitVolts) { SenseMode = senseMode },
            startAmps,
            endAmps,
            pointCount,
            pointInterval)
        {
            PulseWidth = pulseWidth,
            Measurement = measurement ?? new SmuMeasurementSettings(),
            Trigger = trigger ?? new SmuTriggerSettings()
        }, options);
    }

    /// <summary>异步执行电流线性扫描并在返回前确认关断输出。</summary>
    public static Task<IReadOnlyList<SmuSweepPoint>> RunCurrentSweepAsync(
        this ISmuSweepChannel channel,
        double startAmps,
        double endAmps,
        int pointCount,
        TimeSpan pointInterval,
        double voltageLimitVolts,
        TimeSpan? pulseWidth = null,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        SmuTriggerSettings? trigger = null,
        CommandOptions? options = null)
        => Task.Run(
            () => channel.RunCurrentSweep(startAmps, endAmps, pointCount, pointInterval, voltageLimitVolts,
                pulseWidth, senseMode, measurement, trigger, options),
            options?.CancellationToken ?? default);

    /// <summary>按电压线性扫描（直流阶梯或常规脉冲），返回全部测点并在返回前确认关断输出。</summary>
    /// <param name="channel">支持常规扫描的源表通道。</param>
    /// <param name="startVolts">起始电压（V）。</param>
    /// <param name="endVolts">终止电压（V）。</param>
    /// <param name="pointCount">总扫描点数（包含起止端点，范围 2~1,000,000）。</param>
    /// <param name="pointInterval">逐点时间间隔。</param>
    /// <param name="currentLimitAmps">电流保护限值（A）。</param>
    /// <param name="pulseWidth">可选脉冲宽度；null 表示直流阶梯扫描。</param>
    /// <param name="senseMode">感测方式，默认两线感测。</param>
    /// <param name="measurement">每点采样配置，null 使用默认。</param>
    /// <param name="trigger">可选数字触发同步配置。</param>
    /// <param name="options">总超时与取消配置。</param>
    /// <returns>按顺序排列的扫描设定值与 I/V 读数列表。</returns>
    public static IReadOnlyList<SmuSweepPoint> RunVoltageSweep(
        this ISmuSweepChannel channel,
        double startVolts,
        double endVolts,
        int pointCount,
        TimeSpan pointInterval,
        double currentLimitAmps,
        TimeSpan? pulseWidth = null,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        SmuTriggerSettings? trigger = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return channel.RunSweep(new SmuSweepSettings(
            new SmuSourceSettings(SourceMode.Voltage, currentLimitAmps) { SenseMode = senseMode },
            startVolts,
            endVolts,
            pointCount,
            pointInterval)
        {
            PulseWidth = pulseWidth,
            Measurement = measurement ?? new SmuMeasurementSettings(),
            Trigger = trigger ?? new SmuTriggerSettings()
        }, options);
    }

    /// <summary>异步执行电压线性扫描并在返回前确认关断输出。</summary>
    public static Task<IReadOnlyList<SmuSweepPoint>> RunVoltageSweepAsync(
        this ISmuSweepChannel channel,
        double startVolts,
        double endVolts,
        int pointCount,
        TimeSpan pointInterval,
        double currentLimitAmps,
        TimeSpan? pulseWidth = null,
        SmuSenseMode senseMode = SmuSenseMode.TwoWire,
        SmuMeasurementSettings? measurement = null,
        SmuTriggerSettings? trigger = null,
        CommandOptions? options = null)
        => Task.Run(
            () => channel.RunVoltageSweep(startVolts, endVolts, pointCount, pointInterval, currentLimitAmps,
                pulseWidth, senseMode, measurement, trigger, options),
            options?.CancellationToken ?? default);

    /// <summary>异步开启直流输出并保持。</summary>
    public static Task EnableOutputAsync(
        this IDcSourceChannel channel,
        double level,
        SmuSourceSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return Task.Run(() => channel.EnableOutput(level, settings, cancellationToken), cancellationToken);
    }

    /// <summary>异步关断通道输出并查询确认。</summary>
    public static Task DisableOutputAsync(
        this ISmuOutputChannel channel,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return Task.Run(channel.DisableOutput, cancellationToken);
    }

    /// <summary>异步采集单点 I/V 读数（保持当前输出状态）。</summary>
    public static Task<SmuReading> MeasureAsync(
        this ISmuPointMeasurementChannel channel,
        SmuMeasurementSettings? settings = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return Task.Run(() => channel.Measure(settings, options), options?.CancellationToken ?? default);
    }

    /// <summary>异步开启常规重复脉冲输出。</summary>
    public static Task EnablePulseOutputAsync(
        this IPulsedSourceChannel channel,
        SmuPulseSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return Task.Run(() => channel.EnablePulseOutput(settings, cancellationToken), cancellationToken);
    }

    /// <summary>异步读取常规脉冲输出中的最新样本。</summary>
    public static Task<SmuReading> ReadPulseSampleAsync(
        this IPulsedSourceChannel channel,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return Task.Run(() => channel.ReadPulseSample(options), options?.CancellationToken ?? default);
    }

    /// <summary>异步执行有限线性扫描。</summary>
    public static Task<IReadOnlyList<SmuSweepPoint>> RunSweepAsync(
        this ISmuSweepChannel channel,
        SmuSweepSettings settings,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return Task.Run(() => channel.RunSweep(settings, options), options?.CancellationToken ?? default);
    }

    /// <summary>异步执行 2601B-PULSE 专用快沿电流脉冲扫描。</summary>
    public static Task<IReadOnlyList<SmuSweepPoint>> RunFastPulseSweepAsync(
        this ISmuFastPulseChannel channel,
        SmuFastPulseSettings settings,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return Task.Run(() => channel.RunFastPulseSweep(settings, options), options?.CancellationToken ?? default);
    }

    #endregion

    private static void DisableOutputSafely(ISmuOutputChannel output, Exception? failure)
    {
        try
        {
            output.DisableOutput();
        }
        catch (Exception cleanup)
        {
            if (failure is null) throw;
            failure.Data["OutputShutdownError"] = cleanup;
        }
        if (failure is not null)
            failure.Data["OutputOffConfirmed"] = output.IsOutputOffConfirmed;
    }
}
