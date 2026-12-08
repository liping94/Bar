using Spectrometer.Enums;

namespace Spectrometer.Models;

/// <summary>波长扫描参数。波长使用 nm，功率使用 dBm，衰减使用 dB。null 字段保留仪器设置。</summary>
public sealed record SpectrumSweepSettings
{
    /// <summary>扫描中心波长。可与 <see cref="SpanNm"/> 配合设置。</summary>
    public double? CenterWavelengthNm { get; init; }
    /// <summary>扫描波长跨度，即起止波长之间的总宽度。</summary>
    public double? SpanNm { get; init; }
    /// <summary>扫描起始波长。使用起止方式时必须与 <see cref="StopWavelengthNm"/> 一起设置。</summary>
    public double? StartWavelengthNm { get; init; }
    /// <summary>扫描终止波长，必须大于起始波长。起止方式与中心波长及跨度方式互斥。</summary>
    public double? StopWavelengthNm { get; init; }
    /// <summary>仪器的波长分辨率，单位 nm。</summary>
    public double? ResolutionNm { get; init; }
    /// <summary>0 表示自动点数，仅适用于声明支持自动点数的型号。</summary>
    public int? SampleCount { get; init; }
    /// <summary>平均次数。MS9740 将 1 转换为关闭平均。</summary>
    public int? AverageCount { get; init; }
    /// <summary>光谱功率显示的参考电平，单位 dBm。</summary>
    public double? ReferenceLevelDbm { get; init; }
    /// <summary>功率显示纵轴每格的对数刻度，单位 dB/div。</summary>
    public double? LevelScaleDbPerDivision { get; init; }
    /// <summary>AQ6370、CY6362D、AE8600 的灵敏度档位。MS9740 使用 <see cref="VideoBandwidthHz"/>。</summary>
    public SpectrumSensitivity? Sensitivity { get; init; }
    /// <summary>MS9740 的视频带宽，单位 Hz。</summary>
    public int? VideoBandwidthHz { get; init; }
    /// <summary>AQ6370、CY6362D、AE8600 的平滑开关。</summary>
    public bool? SmoothingEnabled { get; init; }
    /// <summary>MS9740 平滑点数，0 表示关闭。</summary>
    public int? SmoothingPoints { get; init; }
    /// <summary>仪器报告波长时使用的介质基准。</summary>
    public SpectrumMedium? Medium { get; init; }
    /// <summary>AQ6370、CY6362D、AE8600 的扫描速度档位。</summary>
    public SpectrumSweepSpeed? SweepSpeed { get; init; }
    /// <summary>null 表示仅采集曲线；默认读取 DFB 分析。</summary>
    public SpectrumAnalysisSettings? Analysis { get; init; } = new();

    /// <summary>在发送命令前校验通用参数和波长范围。型号支持的档位由具体驱动校验。</summary>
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
    /// <summary>仪器执行的分析模式，默认 DFB。</summary>
    public SpectrumAnalysisMode Mode { get; init; } = SpectrumAnalysisMode.Dfb;
    /// <summary>仪器计算谱宽使用的阈值，单位 dB。省略时沿用设备设置。</summary>
    public double? WidthThresholdDb { get; init; }
    /// <summary>AQ6370、CY6362D、AE8600 的 SMSR 掩蔽宽度，单位 nm。</summary>
    public double? SmsrMaskNm { get; init; }
    /// <summary>MS9740 的 SMSR 搜索分辨率，单位 dB。</summary>
    public double? SmsrSearchResolutionDb { get; init; }

    /// <summary>校验模式及数值，并确保 SMSR 参数仅用于 DFB 分析。</summary>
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

/// <summary>扫描与分析配置共用的可选值校验。未设置的值由仪器沿用。</summary>
internal static class SpectrumValidation
{
    /// <summary>已提供的值必须是有限数值。</summary>
    public static void Finite(double? value, string name)
    {
        if (value.HasValue && !double.IsFinite(value.Value)) throw new ArgumentOutOfRangeException(name);
    }

    /// <summary>已提供的值必须是有限正数。</summary>
    public static void Positive(double? value, string name)
    {
        Finite(value, name);
        if (value is <= 0) throw new ArgumentOutOfRangeException(name);
    }

    /// <summary>已提供的枚举值必须是枚举中声明的成员。</summary>
    public static void Defined<T>(T? value, string name) where T : struct, Enum
    {
        if (value.HasValue && !Enum.IsDefined(typeof(T), value.Value)) throw new ArgumentOutOfRangeException(name);
    }
}
