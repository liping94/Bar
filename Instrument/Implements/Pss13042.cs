using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

/// <summary>普赛斯 SM13042 四通道源表。</summary>
/// <param name="options">用于创建或借用设备连接的配置。</param>
[HardwareModel("pss.13042", "PSS 13042", PhysicalChannelCount = PssSourceMeterBase.IndependentChannelCount,
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial])]
public sealed class Pss13042(InstrumentOption options) : PssSourceMeterBase(options);
