using BarChip.Hardware.Core.Interfaces;

namespace Instrument.Implements;

/// <summary>SM13041/13042/13043 的公共源表驱动及厂家公布的系列能力。</summary>
public abstract class PssSourceMeterBase : SourceMeter
{
    /// <summary>三个已登记型号的四个独立物理通道。</summary>
    public const int IndependentChannelCount = 4;

    /// <summary>厂家标称的系列最小输出脉宽为 100 微秒。实际可用脉宽取决于量程、负载和工作条件。</summary>
    public static TimeSpan PublishedMinimumPulseWidth => TimeSpan.FromTicks(1000);

    /// <summary>登记物理通道。通道操作能力待配套型号编程手册确认。</summary>
    protected PssSourceMeterBase(InstrumentOption options) : base(options)
    {
        for (var channel = 1; channel <= IndependentChannelCount; channel++)
            RegisterChannel(new PssSmuChannel(this, channel));
    }
}
