using System.Reflection;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Enums;
using Spectrometer.Implements;

namespace Spectrometer.Models;

/// <summary>描述特定光谱仪型号支持的通信接口、扫描档位与分析能力，供外部调用方查询和动态构建参数界面。</summary>
public sealed record SpectrometerCapabilities
{
    /// <summary>枚举型号标识。</summary>
    public SpectrometerModel Model { get; init; }
    /// <summary>稳定型号 ID，例如 <c>spectrometer.aq6370</c>。</summary>
    public string ModelId { get; init; } = "";
    /// <summary>型号显示名称。</summary>
    public string DisplayName { get; init; } = "";
    /// <summary>型号支持的物理通信方式。</summary>
    public IReadOnlyList<InstrumentConnectionMode> SupportedConnectionModes { get; init; } = Array.Empty<InstrumentConnectionMode>();
    /// <summary>型号支持的光谱分析模式。</summary>
    public IReadOnlyList<SpectrumAnalysisMode> SupportedAnalysisModes { get; init; } = Array.Empty<SpectrumAnalysisMode>();
    /// <summary>支持的波长分辨率档位（nm）；空列表表示未限制固定档位。</summary>
    public IReadOnlyList<double> SupportedResolutions { get; init; } = Array.Empty<double>();
    /// <summary>支持的灵敏度枚举档位；不支持灵敏度枚举（如使用 VBW）时为空列表。</summary>
    public IReadOnlyList<SpectrumSensitivity> SupportedSensitivities { get; init; } = Array.Empty<SpectrumSensitivity>();
    /// <summary>支持的视频带宽档位（Hz）；使用灵敏度枚举的型号为空列表。</summary>
    public IReadOnlyList<int> SupportedVideoBandwidthsHz { get; init; } = Array.Empty<int>();
    /// <summary>固定的采样点数档位；空列表表示可设置连续整数点数或自动点数。</summary>
    public IReadOnlyList<int> SupportedSampleCounts { get; init; } = Array.Empty<int>();
    /// <summary>是否支持将 <see cref="SpectrumSweepSettings.SampleCount"/> 设为 0（自动点数）。</summary>
    public bool SupportsAutoSampleCount { get; init; }
    /// <summary>是否支持设置 <see cref="SpectrumSweepSettings.SweepSpeed"/>。</summary>
    public bool SupportsSweepSpeed { get; init; }
    /// <summary>是否支持设置 <see cref="SpectrumSweepSettings.SmoothingEnabled"/> 开关。</summary>
    public bool SupportsSmoothingSwitch { get; init; }
    /// <summary>支持的平滑点数档位；不支持离散平滑点数的型号为空列表。</summary>
    public IReadOnlyList<int> SupportedSmoothingPoints { get; init; } = Array.Empty<int>();
    /// <summary>是否使用 <see cref="SpectrumAnalysisSettings.SmsrMaskNm"/>（单位 nm）。</summary>
    public bool UsesSmsrMask { get; init; }
    /// <summary>是否使用 <see cref="SpectrumAnalysisSettings.SmsrSearchResolutionDb"/>（单位 dB）。</summary>
    public bool UsesSmsrSearchResolutionDb { get; init; }

    /// <summary>从驱动类型上的 <see cref="HardwareModelAttribute"/> 读取型号 ID、显示名与支持接口，避免重复声明。</summary>
    internal static SpectrometerCapabilities ForDriver<TDriver>(SpectrometerModel model)
        where TDriver : SpectrometerBase
    {
        var driverType = typeof(TDriver);
        var metadata = driverType.GetCustomAttribute<HardwareModelAttribute>(false)
            ?? throw new InvalidOperationException($"驱动 {driverType.Name} 缺少 HardwareModelAttribute 声明。");
        return new SpectrometerCapabilities
        {
            Model = model,
            ModelId = metadata.Id,
            DisplayName = metadata.DisplayName,
            SupportedConnectionModes = InstrumentConnectionCapabilities.GetSupportedModes(driverType)
        };
    }
}
