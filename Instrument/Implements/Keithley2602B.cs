using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// Keithley 2602B 双通道源表。
/// </summary>
[Metadata.InstrumentModel("keithley.2602b", "Keithley 2602B", "TSP 双通道源表，固定通道 a / b。",
    CapabilitiesType = typeof(Models.KeithleyBusinessRanges),
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11 })]
public sealed class Keithley2602B : TspInstrumentBase
{
    /// <summary>
    /// 创建表对象
    /// </summary>
    /// <param name="options">配置选项。</param>
    public Keithley2602B(InstrumentOption options)
        : base(options)
    {
        var commands = new TspCommandExecutor(this);
        ChannelA = new TspSmuChannel(commands, "a");
        ChannelB = new TspSmuChannel(commands, "b");
        RegisterChannel(ChannelA);
        RegisterChannel(ChannelB);
    }

    /// <summary>
    /// 获取 A 通道。
    /// </summary>
    public ITspSmuChannel ChannelA { get; }

    /// <summary>
    /// 获取 B 通道。
    /// </summary>
    public ITspSmuChannel ChannelB { get; }
    
}
