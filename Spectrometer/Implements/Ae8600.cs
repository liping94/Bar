using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>AE8600 光谱仪驱动，复用轨迹协议，读取 A 轨迹功率时使用编号 0。</summary>
[HardwareModel("spectrometer.ae8600", "AE8600",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib])]
public sealed class Ae8600 : SpectrometerBase
{
    private readonly TraceCommandProtocol _protocol;

    /// <summary>将本型号的 A 轨迹功率查询注入共享协议。</summary>
    /// <param name="options">设备连接方式及对应的地址参数。</param>
    public Ae8600(InstrumentOption options) : base(options)
        => _protocol = new TraceCommandProtocol(this, powerQuery: ":TRACE:DATA:Y? 0");

    /// <inheritdoc />
    protected override void ValidateIdentity(string model)
    {
        if (!string.Equals(model, "AE8600", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"配置的光谱仪为 AE8600，实际设备为 {model}。");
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
