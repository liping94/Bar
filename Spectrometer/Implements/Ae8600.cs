using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Models;

namespace Spectrometer.Implements;

[HardwareModel("spectrometer.ae8600", "AE8600",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib })]
public sealed class Ae8600 : SpectrometerBase
{
    private readonly TraceCommandProtocol _protocol;

    public Ae8600(InstrumentOption options) : base(options)
        => _protocol = new TraceCommandProtocol(this, powerQuery: ":TRACE:DATA:Y? 0");

    protected override void ValidateIdentity(string model)
    {
        if (!string.Equals(model, "AE8600", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的光谱仪为 AE8600，实际设备为 {model}。");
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

    protected override SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings) => _protocol.ReadAnalysis(settings);
}
