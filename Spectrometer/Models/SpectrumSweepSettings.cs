using Spectrometer.Enums;

namespace Spectrometer.Models;

/// <summary>波长扫描参数。波长使用 nm，功率使用 dBm，衰减使用 dB。null 字段保留仪器设置。</summary>
public sealed record SpectrumSweepSettings
{
    public double? CenterWavelengthNm { get; init; }
    public double? SpanNm { get; init; }
    public double? StartWavelengthNm { get; init; }
    public double? StopWavelengthNm { get; init; }
    public double? ResolutionNm { get; init; }
    /// <summary>0 表示自动点数，仅适用于声明支持自动点数的型号。</summary>
    public int? SampleCount { get; init; }
    public int? AverageCount { get; init; }
    public double? ReferenceLevelDbm { get; init; }
    public double? LevelScaleDbPerDivision { get; init; }
    public SpectrumSensitivity? Sensitivity { get; init; }
    /// <summary>MS9740 的视频带宽，单位 Hz。</summary>
    public int? VideoBandwidthHz { get; init; }
    /// <summary>AQ6370、CY6362D、AE8600 的平滑开关。</summary>
    public bool? SmoothingEnabled { get; init; }
    /// <summary>MS9740 平滑点数，0 表示关闭。</summary>
    public int? SmoothingPoints { get; init; }
    public SpectrumMedium? Medium { get; init; }
    public SpectrumSweepSpeed? SweepSpeed { get; init; }
    /// <summary>null 表示仅采集曲线；默认读取 DFB 分析。</summary>
    public SpectrumAnalysisSettings? Analysis { get; init; } = new();

    internal void Validate()
    {
        SpectrumValidation.Positive(CenterWavelengthNm, nameof(CenterWavelengthNm));
        SpectrumValidation.Positive(SpanNm, nameof(SpanNm));
        SpectrumValidation.Positive(StartWavelengthNm, nameof(StartWavelengthNm));
        SpectrumValidation.Positive(StopWavelengthNm, nameof(StopWavelengthNm));
        SpectrumValidation.Positive(ResolutionNm, nameof(ResolutionNm));
        SpectrumValidation.Positive(LevelScaleDbPerDivision, nameof(LevelScaleDbPerDivision));
        SpectrumValidation.Finite(ReferenceLevelDbm, nameof(ReferenceLevelDbm));
        SpectrumValidation.Defined(Sensitivity, nameof(Sensitivity));
        SpectrumValidation.Defined(Medium, nameof(Medium));
        SpectrumValidation.Defined(SweepSpeed, nameof(SweepSpeed));
        if ((StartWavelengthNm.HasValue || StopWavelengthNm.HasValue)
            && (CenterWavelengthNm.HasValue || SpanNm.HasValue))
            throw new ArgumentException("起止波长与中心波长/跨度不能同时设置。");
        if (StartWavelengthNm.HasValue != StopWavelengthNm.HasValue)
            throw new ArgumentException("起始和终止波长必须一起设置。");
        if (StopWavelengthNm <= StartWavelengthNm)
            throw new ArgumentException("终止波长必须大于起始波长。");
        if (CenterWavelengthNm.HasValue && SpanNm.HasValue && SpanNm / 2 >= CenterWavelengthNm)
            throw new ArgumentException("扫描范围的起始波长必须大于 0。");
        if (SampleCount is < 0 or 1) throw new ArgumentOutOfRangeException(nameof(SampleCount));
        if (AverageCount is <= 0) throw new ArgumentOutOfRangeException(nameof(AverageCount));
        if (VideoBandwidthHz is <= 0) throw new ArgumentOutOfRangeException(nameof(VideoBandwidthHz));
        if (SmoothingPoints is < 0) throw new ArgumentOutOfRangeException(nameof(SmoothingPoints));
        Analysis?.Validate();
    }
}

/// <summary>DFB/FP 分析参数，保留不同仪器对 SMSR 参数的实际单位。</summary>
public sealed record SpectrumAnalysisSettings
{
    public SpectrumAnalysisMode Mode { get; init; } = SpectrumAnalysisMode.Dfb;
    public double? WidthThresholdDb { get; init; }
    /// <summary>AQ6370、CY6362D、AE8600 的 SMSR 掩蔽宽度，单位 nm。</summary>
    public double? SmsrMaskNm { get; init; }
    /// <summary>MS9740 的 SMSR 搜索分辨率，单位 dB。</summary>
    public double? SmsrSearchResolutionDb { get; init; }

    internal void Validate()
    {
        SpectrumValidation.Defined<SpectrumAnalysisMode>(Mode, nameof(Mode));
        SpectrumValidation.Positive(WidthThresholdDb, nameof(WidthThresholdDb));
        SpectrumValidation.Positive(SmsrSearchResolutionDb, nameof(SmsrSearchResolutionDb));
        SpectrumValidation.Finite(SmsrMaskNm, nameof(SmsrMaskNm));
        if (SmsrMaskNm is < 0) throw new ArgumentOutOfRangeException(nameof(SmsrMaskNm));
        if (Mode != SpectrumAnalysisMode.Dfb && (SmsrMaskNm.HasValue || SmsrSearchResolutionDb.HasValue))
            throw new ArgumentException("SMSR 参数仅适用于 DFB 分析。");
    }
}

internal static class SpectrumValidation
{
    public static void Finite(double? value, string name)
    {
        if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(name);
    }

    public static void Positive(double? value, string name)
    {
        Finite(value, name);
        if (value is <= 0) throw new ArgumentOutOfRangeException(name);
    }

    public static void Defined<T>(T? value, string name) where T : struct, Enum
    {
        if (value.HasValue && !Enum.IsDefined(typeof(T), value.Value)) throw new ArgumentOutOfRangeException(name);
    }
}
