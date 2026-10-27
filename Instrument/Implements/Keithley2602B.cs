using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// Keithley 2602B 双通道源表。
/// </summary>
[Instrument.Metadata.InstrumentModel("keithley.2602b", "Keithley 2602B", "TSP 双通道源表，固定通道 a / b。",
    Aliases = new[] { "Keithley2602B", "2602B" }, CapabilitiesType = typeof(Instrument.Models.KeithleyBusinessRanges))]
public sealed class Keithley2602B : TspInstrumentBase
{
    /// <summary>
    /// 创建表对象
    /// </summary>
    /// <param name="options">配置选项。</param>
    public Keithley2602B(InstrumentOptions options)
        : base(options)
    {
        var commands = new TspCommandExecutor(this);
        ChannelA = new TspSmuChannel(commands, "a");
        ChannelB = new TspSmuChannel(commands, "b");
        RegisterChannel(ChannelA);
        RegisterChannel(ChannelB);
    }

    /// <summary>
    /// 使用已有通信对象；本仪表释放时会 Dispose 该对象，共享连接应传入借用适配器。
    /// </summary>
    /// <param name="communication">仪器通信连接。</param>
    public Keithley2602B(ICommunication communication)
        : base(communication)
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
