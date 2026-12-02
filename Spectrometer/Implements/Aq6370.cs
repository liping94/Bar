using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Models;

namespace Spectrometer.Implements;

[HardwareModel("spectrometer.aq6370", "AQ6370 / B / C / D / E",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11
    ])]
public sealed class Aq6370 : SpectrometerBase
{
    private readonly TraceCommandProtocol _protocol;

    public Aq6370(InstrumentOption options) : base(options)
        => _protocol = new TraceCommandProtocol(this);

    protected override string CommandTerminator => ConnectionMode == InstrumentConnectionMode.Tcp ? "\r\n" : base.CommandTerminator;

    protected override void ValidateIdentity(string model)
    {
        if (model.ToUpperInvariant() is not ("AQ6370" or "AQ6370B" or "AQ6370C" or "AQ6370D" or "AQ6370E"))
            throw new InvalidDataException($"配置的光谱仪为 AQ6370 系列，实际设备为 {model}。");
    }

    protected override void PrepareSessionCore() => _protocol.PrepareSession(ConnectionMode);

    protected override void InitializeProtocolCore() => _protocol.Initialize();

    protected override void ValidateModelSettings(SpectrumSweepSettings settings) => TraceCommandProtocol.ValidateSweepSettings(settings);

    protected override void ValidateAnalysis(SpectrumAnalysisSettings settings) => TraceCommandProtocol.ValidateAnalysisSettings(settings);

    protected override void ConfigureCore(SpectrumSweepSettings settings) => _protocol.Configure(settings);

    protected override void ConfigureAnalysisCore(SpectrumAnalysisSettings settings) => _protocol.ConfigureAnalysis(settings);

    protected override void StartSweepCore() => _protocol.StartSweep();

    protected override bool IsSweepCompleteCore() => _protocol.IsSweepComplete();

    protected override SpectrumTrace ReadSpectrumCore() => _protocol.ReadSpectrum();

    // AQ6370 原版的 DFB 查询与响应格式不同于同系列后续型号。
    protected override SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings)
        => _protocol.ReadAnalysis(settings, legacyDfb: string.Equals(ModelName, "AQ6370", StringComparison.OrdinalIgnoreCase));
}
