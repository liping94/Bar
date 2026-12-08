using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;
using Instrument.Models;

namespace BarChip.Flow.Measurements;

/// <summary>按硬件触发次序配对的源表扫描与 DMM 数字化缓冲区。</summary>
/// <param name="SourcePoints">源表各扫描点，含设定值及实测 I/V。</param>
/// <param name="Samples">DMM 的样本，按触发次序连续排列。</param>
/// <param name="SamplesPerPoint">每个源表点对应的 DMM 样本数，第 i 点从 i × SamplesPerPoint 开始。</param>
public sealed record SynchronizedSmuSweep(IReadOnlyList<SmuSweepPoint> SourcePoints,
    IReadOnlyList<DmmTriggeredSample> Samples, int SamplesPerPoint);

/// <summary>组合源表与数字化仪。调用方在一次申请中租用本次需要的全部设备。</summary>
public static class SynchronizedSmuMeasurements
{
    /// <summary>DMM 等待第一条边沿后，执行 2600 系列常规 TSP 扫描。</summary>
    public static SynchronizedSmuSweep RunSweep(ISmuSweepChannel source, SmuSweepSettings sweep,
        ITriggeredDigitizer digitizer, DmmTriggerSettings acquisition, CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sweep);
        return Capture(digitizer, acquisition, sweep.Trigger, sweep.PointCount, sweep.PointInterval,
            command => source.RunSweep(sweep, command), options);
    }

    /// <summary>DMM 等待第一条边沿后，执行支持专用 Pulser 的快沿电流扫描。</summary>
    public static SynchronizedSmuSweep RunFastPulseSweep(ISmuFastPulseChannel source, SmuFastPulseSettings sweep,
        ITriggeredDigitizer digitizer, DmmTriggerSettings acquisition, CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sweep);
        return Capture(digitizer, acquisition, sweep.Trigger, sweep.PointCount, sweep.Period,
            command => source.RunFastPulseSweep(sweep, command), options);
    }

    /// <summary>武装两个独立采集模块，再执行同一次常规扫描。结果按传入模块的顺序返回。</summary>
    public static (SynchronizedSmuSweep First, SynchronizedSmuSweep Second) RunSweep(
        ISmuSweepChannel source, SmuSweepSettings sweep,
        (ITriggeredDigitizer Digitizer, DmmTriggerSettings Settings) first,
        (ITriggeredDigitizer Digitizer, DmmTriggerSettings Settings) second,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sweep);
        return CapturePair(first, second, sweep.Trigger, sweep.PointCount, sweep.PointInterval,
            command => source.RunSweep(sweep, command), options);
    }

    /// <summary>武装两个独立采集模块，再执行同一次 2601B-PULSE 专用扫描。</summary>
    public static (SynchronizedSmuSweep First, SynchronizedSmuSweep Second) RunFastPulseSweep(
        ISmuFastPulseChannel source, SmuFastPulseSettings sweep,
        (ITriggeredDigitizer Digitizer, DmmTriggerSettings Settings) first,
        (ITriggeredDigitizer Digitizer, DmmTriggerSettings Settings) second,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sweep);
        return CapturePair(first, second, sweep.Trigger, sweep.PointCount, sweep.Period,
            command => source.RunFastPulseSweep(sweep, command), options);
    }

    /// <summary>武装一台采集仪，运行源表并按点返回采集结果。</summary>
    private static SynchronizedSmuSweep Capture(ITriggeredDigitizer digitizer, DmmTriggerSettings acquisition,
        SmuTriggerSettings trigger, int points, TimeSpan pointPeriod,
        Func<CommandOptions, IReadOnlyList<SmuSweepPoint>> runSource, CommandOptions? options)
    {
        ArgumentNullException.ThrowIfNull(digitizer);
        ValidateTiming(acquisition, trigger, points, pointPeriod);
        var (sourcePoints, samples) = digitizer.CaptureTriggered(acquisition, points, runSource, options);
        return PairSamples(sourcePoints, samples, points, acquisition.SamplesPerTrigger);
    }

    /// <summary>利用采集回调依次武装两个模块，两个模块均进入等待后才运行一次源表。</summary>
    private static (SynchronizedSmuSweep First, SynchronizedSmuSweep Second) CapturePair(
        (ITriggeredDigitizer Digitizer, DmmTriggerSettings Settings) first,
        (ITriggeredDigitizer Digitizer, DmmTriggerSettings Settings) second,
        SmuTriggerSettings trigger, int points, TimeSpan pointPeriod,
        Func<CommandOptions, IReadOnlyList<SmuSweepPoint>> runSource, CommandOptions? options)
    {
        ArgumentNullException.ThrowIfNull(first.Digitizer);
        ArgumentNullException.ThrowIfNull(second.Digitizer);
        if (ReferenceEquals(first.Digitizer, second.Digitizer))
            throw new ArgumentException("同步采集需要两个独立的万用表模块。", nameof(second));

        ValidateTiming(first.Settings, trigger, points, pointPeriod);
        ValidateTiming(second.Settings, trigger, points, pointPeriod);
        var ((sourcePoints, secondSamples), firstSamples) = first.Digitizer.CaptureTriggered(first.Settings, points,
            remaining => second.Digitizer.CaptureTriggered(second.Settings, points, runSource, remaining), options);
        return (PairSamples(sourcePoints, firstSamples, points, first.Settings.SamplesPerTrigger),
            PairSamples(sourcePoints, secondSamples, points, second.Settings.SamplesPerTrigger));
    }

    /// <summary>检查源表触发输出和数字化采样窗口是否适合本次点周期。</summary>
    private static void ValidateTiming(DmmTriggerSettings acquisition, SmuTriggerSettings trigger,
        int points, TimeSpan pointPeriod)
    {
        ArgumentNullException.ThrowIfNull(acquisition);
        ArgumentNullException.ThrowIfNull(trigger);
        if (trigger.OutputLines is not { Count: > 0 } || trigger.OutputPulseWidth >= pointPeriod)
            throw new ArgumentException("同步采集须启用源表数字触发输出，且触发宽度须短于点周期。", nameof(trigger));
        var captureSeconds = acquisition.Delay.TotalSeconds + acquisition.SamplesPerTrigger / (double)acquisition.SampleRate;
        if (points > 1 && captureSeconds >= pointPeriod.TotalSeconds)
            throw new ArgumentException("DMM 的采样延时与采样组长度必须小于相邻触发间隔。", nameof(acquisition));
    }

    /// <summary>保留同一次扫描的测点，并校验本模块的样本数可按组对应。</summary>
    private static SynchronizedSmuSweep PairSamples(IReadOnlyList<SmuSweepPoint> sourcePoints,
        IReadOnlyList<DmmTriggeredSample> samples, int points, int samplesPerPoint)
    {
        if (sourcePoints.Count != points || samples.Count != (long)points * samplesPerPoint)
            throw new InvalidOperationException("源表点数与 DMM 采样组数量不匹配。");
        return new(sourcePoints, samples, samplesPerPoint);
    }
}
