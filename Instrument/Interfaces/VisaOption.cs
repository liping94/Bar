using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Implements;

namespace Instrument.Interfaces;

/// <summary>VISA 资源连接配置。COM 直连使用 SerialOption。</summary>
public sealed class VisaOption : InstrumentOption
{
    /// <summary>完整 VISA 资源名，例如 GPIB0::1::INSTR。</summary>
    public string ResourceName { get; init; } = "";

    public override InstrumentConnectionMode ConnectionMode => InstrumentConnectionCapabilities.GetVisaConnectionMode(ResourceName);

    protected internal override ICommunication CreateCommunication() => new VisaCommunication(this);
}
