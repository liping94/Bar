using Spectrometer.Enums;

namespace Spectrometer.Models;

/// <summary>波长扫描参数。波长使用 nm，功率使用 dBm，衰减使用 dB。null 字段保留仪器设置。</summary>
public sealed record SpectrumSweepSettings
{
    /// <summary>完全沿用仪器当前全部扫描参数且不修改分析模式的配置实例。</summary>
    /// <remarks>适用于多点测试前已完成公共参数配置、后续仅希望直接执行扫描而不重发任何设置命令的场景。</remarks>
    public static SpectrumSweepSettings KeepCurrent { get; } = new() { Analysis = null };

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
    /// <summary>本次扫描附带的分析设置；设为 null 时仅采集曲线或保留仪器当前分析模式。</summary>
    /// <remarks>
    /// 默认值为 DFB 分析配置（<see cref="SpectrumAnalysisMode.Dfb"/>），便于单次调用 <see cref="Interfaces.ISpectrometer.SweepAsync"/> 开箱即用。
    /// 若前面已配置为 FP 等模式、后续仅做增量参数修改（如仅改中心波长或 Span），请显式传入 <c>Analysis = null</c>
    /// 或使用 <see cref="Interfaces.SpectrometerExtensions"/> 扩展方法，避免把分析模式重新覆盖为 DFB。
    /// </remarks>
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

    /// <summary>创建 DFB 激光器分析配置。</summary>
    /// <param name="widthThresholdDb">谱宽阈值（dB），省略时沿用仪器当前设置。</param>
    /// <param name="smsrMaskNm">横河系（AQ6370 / CY6362D / AE8600）使用的 SMSR 掩蔽宽度（nm）。</param>
    /// <param name="smsrSearchResolutionDb">安立 MS9740 使用的 SMSR 搜索分辨率（dB）。</param>
    /// <returns>配置好 DFB 模式及对应可选参数的分析设置实例。</returns>
    public static SpectrumAnalysisSettings Dfb(
        double? widthThresholdDb = null,
        double? smsrMaskNm = null,
        double? smsrSearchResolutionDb = null)
        => new()
        {
            Mode = SpectrumAnalysisMode.Dfb,
            WidthThresholdDb = widthThresholdDb,
            SmsrMaskNm = smsrMaskNm,
            SmsrSearchResolutionDb = smsrSearchResolutionDb
        };

    /// <summary>创建法布里–珀罗（FP）激光器分析配置。</summary>
    /// <param name="widthThresholdDb">谱宽阈值（dB），省略时沿用仪器当前设置。</param>
    /// <returns>配置好 FP 模式的分析设置实例。</returns>
    public static SpectrumAnalysisSettings FabryPerot(double? widthThresholdDb = null)
        => new()
        {
            Mode = SpectrumAnalysisMode.FabryPerot,
            WidthThresholdDb = widthThresholdDb
        };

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
