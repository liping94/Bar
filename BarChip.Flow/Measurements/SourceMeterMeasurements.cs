using Instrument.Interfaces;
using Instrument.Models;

namespace BarChip.Flow.Measurements;

/// <summary>业务层组合测量流程，保持主异常，清理失败附在异常数据中。</summary>
public static class SourceMeterMeasurements
{
    public static SmuResult Measure(ISmuChannel channel, SmuConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        cancellationToken.ThrowIfCancellationRequested();
        channel.Configure(configuration);
        Exception? failure = null;
        SmuResult result;
        try
        {
            channel.Start();
            result = channel.ReadResult(cancellationToken);
        }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            try { channel.Stop(); }
            catch (Exception cleanup) when (failure is not null) { failure.Data["OutputShutdownError"] = cleanup; }
        }
        return result with { OutputOffConfirmed = channel.IsOutputOffConfirmed };
    }

    /// <summary>暗电流的电压偏置与测量组合留在业务层，返回有符号的 A。</summary>
    public static double MeasureDarkCurrent(ISmuChannel channel, double biasVolts, double currentLimitAmps,
        CancellationToken cancellationToken = default) =>
        Measure(channel, new SmuConfiguration
        {
            SourceMode = SourceMode.Voltage,
            OutputMode = SmuOutputMode.Dc,
            Level = biasVolts,
            CurrentLimitAmps = currentLimitAmps
        }, cancellationToken).Points[0].CurrentAmps;
}
