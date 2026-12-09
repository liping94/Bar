using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>普赛斯 SM13041 四通道源表。</summary>
[HardwareModel("pss.13041", "PSS 13041", PhysicalChannelCount = IndependentChannelCount,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13041 : PssSourceMeterBase
{
    /// <summary>普赛斯 SM13041 能力描述。</summary>
    public static SourceMeterCapabilities ModelCapabilities { get; } =
        SourceMeterCapabilities.ForDriver<Pss13041>(SourceMeterModel.Pss13041) with
        {
            ChannelProtocolImplemented = false
        };

    /// <summary>使用已配置的连接创建 SM13041 驱动。</summary>
    /// <param name="options">设备连接配置。</param>
    public Pss13041(InstrumentOption options) : base(options) { }

    /// <inheritdoc />
    public override SourceMeterCapabilities Capabilities => ModelCapabilities;

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("13041", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的源表为 PSS 13041，实际设备为 {identity}。");
    }
}
