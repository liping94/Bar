using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>Yokogawa AQ6370 系列光谱仪驱动，复用 A 轨迹扫描协议，并根据设备身份选择 DFB 响应格式。</summary>
[HardwareModel("spectrometer.aq6370", "AQ6370 / B / C / D / E",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11
    ])]
public sealed class Aq6370 : SpectrometerBase
{
    private readonly TraceCommandProtocol _protocol;

    /// <summary>使用系列通用的轨迹查询和平均次数设置。</summary>
    /// <param name="options">设备连接方式及对应的地址参数。</param>
    public Aq6370(InstrumentOption options) : base(options)
        => _protocol = new TraceCommandProtocol(this);

    /// <summary>TCP 命令以 CRLF 结束，其他连接沿用基类终止符。</summary>
    protected override string CommandTerminator => ConnectionMode == InstrumentConnectionMode.Tcp ? "\r\n" : base.CommandTerminator;

    /// <inheritdoc />
    protected override void ValidateIdentity(string model)
    {
        if (model.ToUpperInvariant() is not ("AQ6370" or "AQ6370B" or "AQ6370C" or "AQ6370D" or "AQ6370E"))
            throw new InvalidDataException($"配置的光谱仪为 AQ6370 系列，实际设备为 {model}。");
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
    /// <remarks>原版 AQ6370 的 DFB 使用通用结果查询，后续型号使用 DFB 专用查询。</remarks>
    protected override SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings)
        => _protocol.ReadAnalysis(settings, legacyDfb: string.Equals(ModelName, "AQ6370", StringComparison.OrdinalIgnoreCase));
}
