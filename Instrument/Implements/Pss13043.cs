using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>普赛斯 SM13043 四通道源表。</summary>
[HardwareModel("pss.13043", "PSS 13043", PhysicalChannelCount = IndependentChannelCount,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13043 : PssSourceMeterBase
{
    /// <summary>普赛斯 SM13043 能力描述。</summary>
    public static SourceMeterCapabilities ModelCapabilities { get; } =
        SourceMeterCapabilities.ForDriver<Pss13043>(SourceMeterModel.Pss13043) with
        {
            ChannelProtocolImplemented = false
        };

    /// <summary>使用已配置的连接创建 SM13043 驱动。</summary>
    /// <param name="options">设备连接配置。</param>
    public Pss13043(InstrumentOption options) : base(options) { }

    /// <inheritdoc />
    public override SourceMeterCapabilities Capabilities => ModelCapabilities;

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("13043", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的源表为 PSS 13043，实际设备为 {identity}。");
    }
}
