using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Enums;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>Anritsu MS9740 / A / B 光谱仪驱动，使用该系列的专用短命令扫描、读取 A 轨迹并执行分析。</summary>
[HardwareModel("spectrometer.ms9740", "MS9740 / A / B",
    SupportedConnectionModes = [InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11])]
public sealed class Ms9740 : SpectrometerBase
{
    /// <summary>驱动支持的分辨率档位（nm）。</summary>
    public static IReadOnlyList<double> SupportedResolutions { get; } =
        Array.AsReadOnly([0.03, 0.05, 0.07, 0.1, 0.2, 0.5, 1.0]);

    /// <summary>驱动支持的采样点数档位。</summary>
    public static IReadOnlyList<int> SupportedSampleCounts { get; } =
        Array.AsReadOnly([51, 101, 251, 501, 1001, 2001, 5001, 10001, 20001, 50001]);

    /// <summary>驱动支持的平滑点数档位（0 表示关闭平滑）。</summary>
    public static IReadOnlyList<int> SupportedSmoothingPoints { get; } =
        Array.AsReadOnly([0, 3, 5, 7, 9, 11]);

    /// <summary>驱动接受的视频带宽档位（Hz），供参数校验和调用方选择。</summary>
    public static IReadOnlyList<int> SupportedVideoBandwidthsHz { get; } =
        Array.AsReadOnly([10, 100, 200, 1000, 2000, 10000, 100000, 1000000]);

    /// <summary>MS9740 系列驱动能力描述。</summary>
    public static SpectrometerCapabilities ModelCapabilities { get; } =
        SpectrometerCapabilities.ForDriver<Ms9740>(SpectrometerModel.Ms9740) with
        {
            SupportedAnalysisModes = Array.AsReadOnly([SpectrumAnalysisMode.Dfb, SpectrumAnalysisMode.FabryPerot]),
            SupportedResolutions = SupportedResolutions,
            SupportedVideoBandwidthsHz = SupportedVideoBandwidthsHz,
            SupportedSampleCounts = SupportedSampleCounts,
            SupportsAutoSampleCount = false,
            SupportsSweepSpeed = false,
            SupportsSmoothingSwitch = false,
            SupportedSmoothingPoints = SupportedSmoothingPoints,
            UsesSmsrSearchResolutionDb = true
        };

    /// <summary>使用受支持的 VISA 连接配置构造驱动。</summary>
    /// <param name="options">GPIB 或 VXI-11 连接参数。</param>
    public Ms9740(InstrumentOption options) : base(options) { }

    /// <inheritdoc />
    public override SpectrometerCapabilities Capabilities => ModelCapabilities;

    /// <inheritdoc />
    protected override void ValidateIdentity(string model)
    {
        if (model.ToUpperInvariant() is not ("MS9740" or "MS9740A" or "MS9740B"))
            throw new InvalidDataException($"配置的光谱仪为 MS9740 系列，实际设备为 {model}。");
    }

    /// <inheritdoc />
    /// <remarks>使用绝对电平显示，并设置 10 dB/div。扫描配置可以调整每格刻度。</remarks>
    protected override void InitializeProtocolCore()
    {
        Execute("DSP NRM");
        Execute("LOG 10");
    }

    /// <inheritdoc />
    /// <remarks>采样点数、视频带宽和平滑点数使用设备的离散档位。</remarks>
    protected override void ValidateModelSettings(SpectrumSweepSettings settings)
    {
        if (settings.Sensitivity.HasValue || settings.SmoothingEnabled.HasValue || settings.SweepSpeed.HasValue)
            throw new NotSupportedException("MS9740 使用 VideoBandwidthHz 和 SmoothingPoints 设置灵敏度及平滑。");
        if (settings.SampleCount is { } sampleCount && !SupportedSampleCounts.Contains(sampleCount))
            throw new ArgumentOutOfRangeException(nameof(settings.SampleCount), "MS9740 采样点数档位无效。");
        if (settings.VideoBandwidthHz is { } bandwidth && !SupportedVideoBandwidthsHz.Contains(bandwidth))
            throw new ArgumentOutOfRangeException(nameof(settings.VideoBandwidthHz), "MS9740 视频带宽档位无效。");
        if (settings.SmoothingPoints is { } smoothing && !SupportedSmoothingPoints.Contains(smoothing))
            throw new ArgumentOutOfRangeException(nameof(settings.SmoothingPoints));
    }

    /// <inheritdoc />
    /// <remarks>DFB 的 SMSR 参数是搜索分辨率，单位 dB。</remarks>
    protected override void ValidateAnalysis(SpectrumAnalysisSettings settings)
    {
        if (settings.SmsrMaskNm.HasValue)
            throw new NotSupportedException("MS9740 使用单位为 dB 的 SmsrSearchResolutionDb。");
        if (settings.SmsrSearchResolutionDb is < 0.1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(settings.SmsrSearchResolutionDb));
        if (settings.WidthThresholdDb is < 0.1 or > 50)
            throw new ArgumentOutOfRangeException(nameof(settings.WidthThresholdDb));
    }

    /// <inheritdoc />
    /// <remarks>起止波长通过 WSS 一次写入。平均次数为 1 或平滑点数为 0 时关闭对应功能。</remarks>
    protected override void ConfigureCore(SpectrumSweepSettings settings)
    {
        Set("CNT", settings.CenterWavelengthNm);
        Set("SPN", settings.SpanNm);
        if (settings.StartWavelengthNm is { } start && settings.StopWavelengthNm is { } stop)
            Execute($"WSS {SpectrumProtocol.Number(start)},{SpectrumProtocol.Number(stop)}");
        Set("RES", settings.ResolutionNm);
        Set("RLV", settings.ReferenceLevelDbm);
        Set("LOG", settings.LevelScaleDbPerDivision);
        Set("MPT", settings.SampleCount);
        Set("VBW", settings.VideoBandwidthHz);
        if (settings.AverageCount.HasValue)
            Execute(settings.AverageCount == 1 ? "AVT OFF" : "AVT " + SpectrumProtocol.Number(settings.AverageCount.Value));
        if (settings.SmoothingPoints.HasValue)
            Execute(settings.SmoothingPoints == 0 ? "SMT OFF" : "SMT " + SpectrumProtocol.Number(settings.SmoothingPoints.Value));
        if (settings.Medium.HasValue) Execute(settings.Medium == SpectrumMedium.Air ? "WDP AIR" : "WDP VACUUM");
        if (settings.Analysis is not null) ConfigureAnalysisCore(settings.Analysis);
    }

    /// <inheritdoc />
    /// <remarks>FP 命令可携带谱宽阈值。DFB 模式的谱宽阈值和 SMSR 搜索分辨率分别设置。</remarks>
    protected override void ConfigureAnalysisCore(SpectrumAnalysisSettings settings)
    {
        if (settings.Mode == SpectrumAnalysisMode.FabryPerot) { Execute(FpCommand(settings)); return; }
        Execute("AP DFB");
        if (settings.WidthThresholdDb is { } width)
            Execute("AP DFB,NDW," + SpectrumProtocol.Number(width));
        if (settings.SmsrSearchResolutionDb.HasValue)
            Execute("AP DFB,SRES," + SpectrumProtocol.Number(settings.SmsrSearchResolutionDb.Value));
    }

    /// <inheritdoc />
    /// <remarks>选中 A 轨迹并设为可写，再由 SSI 启动单次扫描。</remarks>
    protected override void StartSweepCore()
    {
        Execute("TSL A");
        Execute("TTP A,WRITE");
        Execute("SSI");
    }

    /// <inheritdoc />
    /// <remarks>使用 MOD? 查询运行状态。0 表示停止，1 和 2 继续等待。</remarks>
    protected override bool IsSweepCompleteCore()
    {
        var state = SpectrumProtocol.Integer(Query("MOD?"));
        if (state is < 0 or > 2) throw new InvalidDataException("MS9740 扫描状态无效。");
        return state == 0;
    }

    /// <inheritdoc />
    /// <remarks>DCA? 返回起止波长和点数，DQA? 返回对应的功率数组。</remarks>
    protected override SpectrumTrace ReadSpectrumCore()
    {
        var configurationResponse = Query("DCA?");
        var configuration = SpectrumProtocol.Values(configurationResponse);
        if (configuration.Length != 3 || !double.IsFinite(configuration[0]) || !double.IsFinite(configuration[1])
            || configuration[0] <= 0 || configuration[1] <= configuration[0])
            throw new InvalidDataException("MS9740 轨迹的起止波长或点数无效。");
        var count = SpectrumProtocol.PointCount(configuration[2]);
        var powerResponse = Query("DQA?");
        var powers = SpectrumProtocol.Values(powerResponse);
        if (powers.Length != count) throw new InvalidDataException("MS9740 功率数组与设备声明的点数不一致。");
        // 设备未逐点返回波长，按起止值等距还原，并用设备返回的终止值固定最后一点。
        var wavelengths = new double[count];
        var step = (configuration[1] - configuration[0]) / (count - 1);
        for (var index = 0; index < count; index++) wavelengths[index] = configuration[0] + index * step;
        wavelengths[^1] = configuration[1];
        return SpectrumProtocol.Trace(wavelengths, powers, configurationResponse, powerResponse);
    }

    /// <inheritdoc />
    /// <remarks>DFB 结果有 DFBNDW 标识和 11 个数值，FP 结果有 8 个数值。波长类指标已使用 nm。</remarks>
    protected override SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings)
    {
        Execute("TSL A");
        var dfb = settings.Mode == SpectrumAnalysisMode.Dfb;
        Execute(dfb ? "AP DFB" : FpCommand(settings));
        var response = Query(dfb ? "APR? DFBNDW" : "APR?");
        const string dfbPrefix = "DFBNDW,";
        var data = response.TrimStart();
        if (dfb)
        {
            if (!data.StartsWith(dfbPrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("MS9740 的 DFB 分析缺少 DFBNDW 响应标识。");
            data = data[dfbPrefix.Length..];
        }
        var values = SpectrumProtocol.Values(data);
        var expected = dfb ? 11 : 8;
        if (values.Length != expected)
            throw new InvalidDataException($"MS9740 分析返回 {values.Length} 项，当前协议要求 {expected} 项。");
        var result = new SpectrumAnalysisResult(settings.Mode, response, Array.AsReadOnly(values));
        if (settings.Mode == SpectrumAnalysisMode.FabryPerot)
            return result with
            {
                SpectralWidthNm = SpectrumProtocol.Metric(values[0]), CenterWavelengthNm = SpectrumProtocol.Metric(values[1]),
                PeakWavelengthNm = SpectrumProtocol.Metric(values[2]), PeakPowerDbm = SpectrumProtocol.Metric(values[3]),
                ModeCount = SpectrumProtocol.Metric(values[4]), ModeSpacingNm = SpectrumProtocol.Metric(values[5]),
                TotalPowerDbm = SpectrumProtocol.Metric(values[6]), StandardDeviationNm = SpectrumProtocol.Metric(values[7])
            };
        return result with
        {
            SmsrDb = SpectrumProtocol.Metric(values[0]), RmsWidthNm = SpectrumProtocol.Metric(values[1]),
            PeakWavelengthNm = SpectrumProtocol.Metric(values[2]), PeakPowerDbm = SpectrumProtocol.Metric(values[3]),
            SecondPeakWavelengthNm = SpectrumProtocol.Metric(values[4]), SecondPeakPowerDbm = SpectrumProtocol.Metric(values[5]),
            ModeOffsetNm = SpectrumProtocol.Metric(values[6]), StopBandNm = SpectrumProtocol.Metric(values[7]),
            CenterOffsetNm = SpectrumProtocol.Metric(values[8]), StandardDeviationNm = SpectrumProtocol.Metric(values[9]),
            SpectralWidthNm = SpectrumProtocol.Metric(values[10])
        };
    }

    /// <summary>只写入调用方已设置的数值，保留省略项的仪器设置。</summary>
    private void Set(string command, double? value)
    {
        if (value.HasValue) Execute(command + " " + SpectrumProtocol.Number(value.Value));
    }

    /// <summary>生成 FP 分析命令。提供谱宽阈值时将其附在命令中。</summary>
    private static string FpCommand(SpectrumAnalysisSettings settings)
        => settings.WidthThresholdDb is { } width ? "AP FP," + SpectrumProtocol.Number(width) : "AP FP";
}
