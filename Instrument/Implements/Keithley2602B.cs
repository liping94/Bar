using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// Keithley 2602B 双通道源表。
/// </summary>
public sealed class Keithley2602B : TspInstrumentBase
{
    /// <summary>
    /// 创建表对象
    /// </summary>
    /// <param name="options"></param>
    public Keithley2602B(InstrumentOptions options)
        : base(options)
    {
        var commands = new TspCommandExecutor(this);
        ChannelA = new TspSmuChannel(commands, "a");
        ChannelB = new TspSmuChannel(commands, "b");
        RegisterChannel(ChannelA);
        RegisterChannel(ChannelB);
    }

    internal Keithley2602B(ICommunication communication)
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
