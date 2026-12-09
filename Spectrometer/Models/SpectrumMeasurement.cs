using Spectrometer.Enums;

namespace Spectrometer.Models;

/// <summary>同次扫描的完整数据，业务层自行关联工位及测量点。</summary>
/// <param name="Trace">本次扫描读取的 A 轨迹。</param>
/// <param name="Analysis">本次扫描的分析结果。仅采集曲线时为 null。</param>
public sealed record SpectrumMeasurement(SpectrumTrace Trace, SpectrumAnalysisResult? Analysis);

/// <summary>A 轨迹，保留点的顺序和全部原始响应。无效功率样本为 NaN。</summary>
/// <param name="WavelengthsNm">按递增顺序排列的波长，单位 nm。</param>
/// <param name="PowersDbm">与波长逐点对应的功率，单位 dBm。缺测保留原索引。</param>
/// <param name="RawResponses">按驱动查询顺序保留的原始响应，可用于核对声明点数、单位及解析结果。</param>
public sealed record SpectrumTrace(
    IReadOnlyList<double> WavelengthsNm,
    IReadOnlyList<double> PowersDbm,
    IReadOnlyList<string> RawResponses);

/// <summary>光谱仪的 DFB 或 FP 分析结果。型号或模式未提供的指标，以及设备报告的缺测指标，均为 null。</summary>
/// <param name="Mode">生成该结果的分析模式。</param>
/// <param name="RawResponse">设备返回的完整分析文本。</param>
/// <param name="RawValues">按设备顺序保存的数值，保留原始单位和缺测标记。</param>
public sealed record SpectrumAnalysisResult(SpectrumAnalysisMode Mode, string RawResponse, IReadOnlyList<double> RawValues)
{
    /// <summary>峰值波长，单位 nm。</summary>
    public double? PeakWavelengthNm { get; init; }
    /// <summary>峰值光功率，单位 dBm。</summary>
    public double? PeakPowerDbm { get; init; }
    /// <summary>仪器分析得到的中心波长，单位 nm。</summary>
    public double? CenterWavelengthNm { get; init; }
    /// <summary>仪器按所选分析模式和阈值返回的光谱宽度，单位 nm。</summary>
    public double? SpectralWidthNm { get; init; }
    /// <summary>仪器直接报告的边模抑制比（SMSR），单位 dB。</summary>
    public double? SmsrDb { get; init; }
    /// <summary>主峰短波长侧的边模抑制比，单位 dB。</summary>
    public double? LeftSmsrDb { get; init; }
    /// <summary>主峰长波长侧的边模抑制比，单位 dB。</summary>
    public double? RightSmsrDb { get; init; }
    /// <summary>仪器报告的边模波长偏移，单位 nm，沿用设备的符号定义。</summary>
    public double? ModeOffsetNm { get; init; }
    /// <summary>主峰短波长侧的边模波长偏移，单位 nm。</summary>
    public double? LeftModeOffsetNm { get; init; }
    /// <summary>主峰长波长侧的边模波长偏移，单位 nm。</summary>
    public double? RightModeOffsetNm { get; init; }
    /// <summary>仪器分析返回的信噪比，单位 dB。</summary>
    public double? SignalToNoiseRatioDb { get; init; }
    /// <summary>仪器分析返回的总光功率，单位 dBm。</summary>
    public double? TotalPowerDbm { get; init; }
    /// <summary>FP 分析识别到的模式数。</summary>
    public double? ModeCount { get; init; }
    /// <summary>FP 分析返回的模式间隔，单位 nm。</summary>
    public double? ModeSpacingNm { get; init; }
    /// <summary>仪器分析识别的第二峰波长，单位 nm。</summary>
    public double? SecondPeakWavelengthNm { get; init; }
    /// <summary>仪器分析识别的第二峰光功率，单位 dBm。</summary>
    public double? SecondPeakPowerDbm { get; init; }
    /// <summary>仪器报告的禁带宽度，单位 nm。</summary>
    public double? StopBandNm { get; init; }
    /// <summary>仪器报告的中心波长偏移，单位 nm。</summary>
    public double? CenterOffsetNm { get; init; }
    /// <summary>仪器分析返回的波长标准差，单位 nm。</summary>
    public double? StandardDeviationNm { get; init; }
    /// <summary>仪器分析返回的均方根谱宽，单位 nm。</summary>
    public double? RmsWidthNm { get; init; }
    /// <summary>仪器分析返回的 Krms 谱宽系数指标（通常为 20 dB 谱宽相关系数值）。</summary>
    public double? Krms { get; init; }
}
