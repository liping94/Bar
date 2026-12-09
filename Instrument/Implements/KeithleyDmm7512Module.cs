using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>DMM7512 的独立采集模块，对应机箱内一个 IP、一份触发模型和一套缓冲区。</summary>
[HardwareModel(KeithleyDmm7512Module.ModelId, "Keithley DMM7512",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Vxi11])]
public sealed class KeithleyDmm7512Module : ScpiTriggeredDigitalMultimeter
{
    /// <summary>硬件目录为 DMM7512 及其独立模块使用的型号标识。</summary>
    public const string ModelId = "keithley.dmm7512";

    /// <summary>Keithley DMM7512 能力描述。</summary>
    public static DigitalMultimeterCapabilities ModelCapabilities { get; } =
        DigitalMultimeterCapabilities.ForDriver<KeithleyDmm7512Module>(DigitalMultimeterModel.KeithleyDmm7512) with
        {
            MaximumCurrentRangeAmps = 3,
            SupportsTriggeredDigitizer = true,
            IsDualModuleChassis = true
        };

    /// <summary>通过单模块通信配置创建驱动。模块需先切换到 SCPI 命令集。</summary>
    /// <param name="options">该模块的连接配置。</param>
    public KeithleyDmm7512Module(InstrumentOption options) : this(options, "dmm7512") { }

    /// <summary>双模块宿主通过测量来源名称标识读数来自哪个模块。</summary>
    internal KeithleyDmm7512Module(InstrumentOption options, string measurementSource)
        : base(options, measurementSource) { }

    /// <inheritdoc />
    public override DigitalMultimeterCapabilities Capabilities => ModelCapabilities;

    /// <summary>该模块的直流和数字化电流测量最高使用 3 A 量程。</summary>
    private protected override double MaximumCurrentRangeAmps => 3;

    /// <inheritdoc />
    protected override void ValidateIdentity(string identity)
    {
        if (!identity.Contains("DMM7512", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的万用表为 Keithley DMM7512，实际设备为 {identity}。");
    }

    /// <summary>EXT TRIG 是双向端子，接收外部边沿时禁用该端子的触发输出。</summary>
    private protected override void ConfigureExternalTriggerInput() => Execute(":TRIG:EXT:OUT:STIM NONE");
}
