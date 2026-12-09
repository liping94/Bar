using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>普赛斯 SM13042 四通道源表。</summary>
[HardwareModel("pss.13042", "PSS 13042", PhysicalChannelCount = IndependentChannelCount,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13042 : PssSourceMeterBase
{
    /// <summary>普赛斯 SM13042 能力描述。</summary>
    public static SourceMeterCapabilities ModelCapabilities { get; } =
        SourceMeterCapabilities.ForDriver<Pss13042>(SourceMeterModel.Pss13042) with
        {
            ChannelProtocolImplemented = false
        };

    /// <summary>使用已配置的连接创建 SM13042 驱动。</summary>
    /// <param name="options">设备连接配置。</param>
    public Pss13042(InstrumentOption options) : base(options) { }

    /// <inheritdoc />
    public override SourceMeterCapabilities Capabilities => ModelCapabilities;

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("13042", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的源表为 PSS 13042，实际设备为 {identity}。");
    }
}
