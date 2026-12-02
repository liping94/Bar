using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Enums;
using Spectrometer.Models;

namespace Spectrometer.Implements;

[HardwareModel("spectrometer.ms9740", "MS9740 / A / B",
    SupportedConnectionModes = [InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11])]
public sealed class Ms9740 : SpectrometerBase
{
    public static IReadOnlyList<int> SupportedVideoBandwidthsHz { get; } =
        Array.AsReadOnly(new[] { 10, 100, 200, 1000, 2000, 10000, 100000, 1000000 });

    public Ms9740(InstrumentOption options) : base(options) { }

    protected override void ValidateIdentity(string model)
    {
        if (model.ToUpperInvariant() is not ("MS9740" or "MS9740A" or "MS9740B"))
            throw new InvalidDataException($"配置的光谱仪为 MS9740 系列，实际设备为 {model}。");
    }

    protected override void InitializeProtocolCore()
    {
        Execute("DSP NRM");
        Execute("LOG 10");
    }

    protected override void ValidateModelSettings(SpectrumSweepSettings settings)
    {
        if (settings.Sensitivity.HasValue || settings.SmoothingEnabled.HasValue || settings.SweepSpeed.HasValue)
            throw new NotSupportedException("MS9740 使用 VideoBandwidthHz 和 SmoothingPoints 设置灵敏度及平滑。");
        if (settings.SampleCount.HasValue && settings.SampleCount is not (51 or 101 or 251 or 501 or 1001 or 2001 or 5001 or 10001 or 20001 or 50001))
            throw new ArgumentOutOfRangeException(nameof(settings.SampleCount), "MS9740 采样点数档位无效。");
        if (settings.VideoBandwidthHz is { } bandwidth && !SupportedVideoBandwidthsHz.Contains(bandwidth))
            throw new ArgumentOutOfRangeException(nameof(settings.VideoBandwidthHz), "MS9740 视频带宽档位无效。");
        if (settings.SmoothingPoints.HasValue && settings.SmoothingPoints is not (0 or 3 or 5 or 7 or 9 or 11))
            throw new ArgumentOutOfRangeException(nameof(settings.SmoothingPoints));
    }

    protected override void ValidateAnalysis(SpectrumAnalysisSettings settings)
    {
        if (settings.SmsrMaskNm.HasValue)
            throw new NotSupportedException("MS9740 使用单位为 dB 的 SmsrSearchResolutionDb。");
        if (settings.SmsrSearchResolutionDb is < 0.1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(settings.SmsrSearchResolutionDb));
        if (settings.WidthThresholdDb is < 0.1 or > 50)
            throw new ArgumentOutOfRangeException(nameof(settings.WidthThresholdDb));
    }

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

    protected override void ConfigureAnalysisCore(SpectrumAnalysisSettings settings)
    {
        if (settings.Mode == SpectrumAnalysisMode.FabryPerot) { Execute(FpCommand(settings)); return; }
        Execute("AP DFB");
        if (settings.WidthThresholdDb is { } width)
            Execute("AP DFB,NDW," + SpectrumProtocol.Number(width));
        if (settings.SmsrSearchResolutionDb.HasValue)
            Execute("AP DFB,SRES," + SpectrumProtocol.Number(settings.SmsrSearchResolutionDb.Value));
    }

    protected override void StartSweepCore()
    {
        Execute("TSL A");
        Execute("TTP A,WRITE");
        Execute("SSI");
    }

    protected override bool IsSweepCompleteCore()
    {
        var state = SpectrumProtocol.Integer(Query("MOD?"));
        if (state is < 0 or > 2) throw new InvalidDataException("MS9740 扫描状态无效。");
        return state == 0;
    }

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
        var wavelengths = new double[count];
        var step = (configuration[1] - configuration[0]) / (count - 1);
        for (var index = 0; index < count; index++) wavelengths[index] = configuration[0] + index * step;
        wavelengths[^1] = configuration[1];
        return SpectrumProtocol.Trace(wavelengths, powers, configurationResponse, powerResponse);
    }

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

    private void Set(string command, double? value)
    {
        if (value.HasValue) Execute(command + " " + SpectrumProtocol.Number(value.Value));
    }

    private static string FpCommand(SpectrumAnalysisSettings settings)
        => settings.WidthThresholdDb is { } width ? "AP FP," + SpectrumProtocol.Number(width) : "AP FP";
}
