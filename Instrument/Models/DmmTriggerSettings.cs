using Instrument.Interfaces;

namespace Instrument.Models;

/// <summary>DMM 外部触发数字化设置，每个下降沿启动一组电压或电流采样。</summary>
/// <param name="Function">采样量，使用电压（V）或电流（A）。</param>
/// <param name="Range">数字化固定量程，单位与采样量一致。</param>
/// <param name="SampleRate">组内采样率，每秒采样数。</param>
public sealed record DmmTriggerSettings(MeasurementFunction Function, double Range, int SampleRate = 1_000_000)
{
    /// <summary>每个触发边沿采多少个连续样本，默认每点一个。</summary>
    public int SamplesPerTrigger { get; init; } = 1;

    /// <summary>从收到硬件边沿到开始采样的附加等待。硬件自身延迟独立于此值。</summary>
    public TimeSpan Delay { get; init; }

    /// <summary>空值使用模块背板的 EXT TRIG 输入。1–6 使用数字 I/O 线，DMM6500 需配置通讯卡。</summary>
    public int? DigitalInputLine { get; init; }
}

/// <summary>DMM 数字化读数和仪表缓冲区的相对时间。</summary>
/// <param name="Value">有符号的读数，单位由采集设置决定。</param>
/// <param name="RelativeSeconds">相对于该缓冲区首个样本的仪器时间（秒）。</param>
public readonly record struct DmmTriggeredSample(double Value, double RelativeSeconds);
