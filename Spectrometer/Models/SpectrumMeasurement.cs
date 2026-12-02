using Spectrometer.Enums;

namespace Spectrometer.Models;

/// <summary>同次扫描的完整数据，业务层自行关联工位及测量点。</summary>
public sealed record SpectrumMeasurement(SpectrumTrace Trace, SpectrumAnalysisResult? Analysis);

/// <summary>A 轨迹，保留点的顺序和全部原始响应。无效功率样本为 NaN。</summary>
public sealed record SpectrumTrace(
    IReadOnlyList<double> WavelengthsNm,
    IReadOnlyList<double> PowersDbm,
    IReadOnlyList<string> RawResponses);

/// <summary>缺测指标为 null，RawValues 保留仪器顺序和原始单位。</summary>
public sealed record SpectrumAnalysisResult(SpectrumAnalysisMode Mode, string RawResponse, IReadOnlyList<double> RawValues)
{
    public double? PeakWavelengthNm { get; init; }
    public double? PeakPowerDbm { get; init; }
    public double? CenterWavelengthNm { get; init; }
    public double? SpectralWidthNm { get; init; }
    public double? SmsrDb { get; init; }
    public double? LeftSmsrDb { get; init; }
    public double? RightSmsrDb { get; init; }
    public double? ModeOffsetNm { get; init; }
    public double? LeftModeOffsetNm { get; init; }
    public double? RightModeOffsetNm { get; init; }
    public double? SignalToNoiseRatioDb { get; init; }
    public double? TotalPowerDbm { get; init; }
    public double? ModeCount { get; init; }
    public double? ModeSpacingNm { get; init; }
    public double? SecondPeakWavelengthNm { get; init; }
    public double? SecondPeakPowerDbm { get; init; }
    public double? StopBandNm { get; init; }
    public double? CenterOffsetNm { get; init; }
    public double? StandardDeviationNm { get; init; }
    public double? RmsWidthNm { get; init; }
}
