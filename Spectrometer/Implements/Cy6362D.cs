using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>CY6362D 光谱仪驱动，复用轨迹协议，平均次数通过 A 轨迹的 RAVG 属性设置。</summary>
[HardwareModel("spectrometer.cy6362d", "CY6362D",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11
    ])]
public sealed class Cy6362D : SpectrometerBase
{
    private readonly TraceCommandProtocol _protocol;

    /// <summary>使用 CY6362D 的轨迹平均设置命令。</summary>
    /// <param name="options">设备连接方式及对应的地址参数。</param>
    public Cy6362D(InstrumentOption options) : base(options)
        => _protocol = new TraceCommandProtocol(this, averageCommand: ":TRACe:ATTRibute:RAVG:TRA");

    /// <inheritdoc />
    protected override void ValidateIdentity(string model)
    {
        if (!string.Equals(model, "CY6362D", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的光谱仪为 CY6362D，实际设备为 {model}。");
    }

    /// <inheritdoc />
    protected override void PrepareSessionCore() => _protocol.PrepareSession(ConnectionMode);

    /// <inheritdoc />
    protected override void InitializeProtocolCore() => _protocol.Initialize();

    /// <inheritdoc />
    protected override void ValidateModelSettings(SpectrumSweepSettings settings) => TraceCommandProtocol.ValidateSweepSettings(settings);

    /// <inheritdoc />
    protected override void ValidateAnalysis(SpectrumAnalysisSettings settings) => TraceCommandProtocol.ValidateAnalysisSettings(settings);

    /// <inheritdoc />
    protected override void ConfigureCore(SpectrumSweepSettings settings) => _protocol.Configure(settings);

    /// <inheritdoc />
    protected override void ConfigureAnalysisCore(SpectrumAnalysisSettings settings) => _protocol.ConfigureAnalysis(settings);

    /// <inheritdoc />
    protected override void StartSweepCore() => _protocol.StartSweep();

    /// <inheritdoc />
    protected override bool IsSweepCompleteCore() => _protocol.IsSweepComplete();

    /// <inheritdoc />
    protected override SpectrumTrace ReadSpectrumCore() => _protocol.ReadSpectrum();

    /// <inheritdoc />
    protected override SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings) => _protocol.ReadAnalysis(settings);
}
