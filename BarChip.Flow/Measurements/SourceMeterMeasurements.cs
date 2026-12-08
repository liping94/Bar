using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;
using Instrument.Models;

namespace BarChip.Flow.Measurements;

/// <summary>业务层组合测量流程，保持主异常，清理失败附在异常数据中。</summary>
public static class SourceMeterMeasurements
{
    /// <summary>施加直流偏置，读取一次 I/V，再确认关断。</summary>
    public static SmuReading Measure(ISmuChannel channel, double level, SmuSourceSettings source,
        SmuMeasurementSettings? measurement = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        if (channel is not IDcSourceChannel output || channel is not ISmuPointMeasurementChannel meter)
            throw new NotSupportedException($"通道 {channel.Name} 需要支持直流输出和单点测量。");

        output.EnableOutput(level, source, cancellationToken);
        Exception? failure = null;
        try
        {
            return meter.Measure(measurement, new CommandOptions { CancellationToken = cancellationToken });
        }
        catch (Exception error) { failure = error; throw; }
        finally { DisableOutput(output, failure); }
    }

    /// <summary>暗电流的电压偏置与测量组合留在业务层，返回有符号的 A。</summary>
    public static double MeasureDarkCurrent(ISmuChannel channel, double biasVolts, double currentLimitAmps,
        CancellationToken cancellationToken = default) =>
        Measure(channel, biasVolts, new SmuSourceSettings(SourceMode.Voltage, currentLimitAmps),
            cancellationToken: cancellationToken).CurrentAmps;

    /// <summary>保持直流输出，直到调用方的采集操作完成，再确认关断。</summary>
    public static async Task<TResult> WithDcOutputAsync<TResult>(IDcSourceChannel channel,
        double level, SmuSourceSettings source, Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(operation);
        channel.EnableOutput(level, source, cancellationToken);

        Exception? failure = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await operation(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) { failure = error; throw; }
        finally { DisableOutput(channel, failure); }
    }

    private static void DisableOutput(ISmuOutputChannel output, Exception? failure)
    {
        try { output.DisableOutput(); }
        catch (Exception cleanup) when (failure is not null) { failure.Data["OutputShutdownError"] = cleanup; }
        if (failure is not null) failure.Data["OutputOffConfirmed"] = output.IsOutputOffConfirmed;
    }
}
