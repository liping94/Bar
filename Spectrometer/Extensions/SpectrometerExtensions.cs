using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Enums;
using Spectrometer.Models;

namespace Spectrometer.Interfaces;

/// <summary>为 <see cref="ISpectrometer"/> 提供逐点增量调参、快捷扫描及光谱分析的扩展方法。</summary>
/// <remarks>
/// 设计说明：
/// <list type="bullet">
/// <item>核心接口 <see cref="ISpectrometer"/> 保持精简稳定的契约，常用参数的单项/成对快捷调整通过本扩展类提供，避免接口随仪器参数数量无限膨胀。</item>
/// <item>同一条已打开连接在首次操作完成握手与 <c>*IDN?</c> 初始化后，后续调用这些扩展方法<b>不会重复初始化</b>。</item>
/// <item>所有只修改扫描参数的扩展方法内部均显式设置 <c>Analysis = null</c>，不会意外覆盖仪器当前已配置的 DFB / FP 分析模式或阈值。</item>
/// <item>各扩展方法内部统一委托给 <see cref="ISpectrometer.ConfigureAsync"/>、<see cref="ISpectrometer.SweepAsync"/> 或 <see cref="ISpectrometer.ReadAnalysisAsync"/>，完整保留参数校验、会话锁、总超时预算与 <see cref="ISpectrometer.TraceHandler"/> 日志跟踪。</item>
/// </list>
/// </remarks>
public static class SpectrometerExtensions
{
    #region 波长窗口与范围增量调整

    /// <summary>仅更新仪器的扫描中心波长（nm），其余扫描参数与分析模式均保持不变。</summary>
    /// <remarks>适用于多点测试前已完成公共参数配置，随后在每个测试点单独切换中心波长的场景。首次初始化完成后再次调用不会重复执行握手。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="centerWavelengthNm">目标中心波长，单位 nm（必须为有限正数）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="centerWavelengthNm"/> 不是有限正数。</exception>
    public static Task SetCenterWavelengthAsync(
        this ISpectrometer spectrometer,
        double centerWavelengthNm,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            CenterWavelengthNm = centerWavelengthNm,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新仪器的扫描波长跨度（Span，nm），其余扫描参数与分析模式均保持不变。</summary>
    /// <remarks>在保持中心波长不变的情况下缩小或放大扫描窗口；仅下发 Span 命令，不会重置分析模式。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="spanNm">目标波长跨度，单位 nm（必须为有限正数）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="spanNm"/> 不是有限正数。</exception>
    public static Task SetSpanAsync(
        this ISpectrometer spectrometer,
        double spanNm,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            SpanNm = spanNm,
            Analysis = null
        }, options);
    }

    /// <summary>在单次会话事务内同时设置中心波长与扫描跨度（nm），其余参数与分析模式保持不变。</summary>
    /// <remarks>相比连续调用 <see cref="SetCenterWavelengthAsync"/> 和 <see cref="SetSpanAsync"/>，本方法只获取一次会话锁并在同一事务内校验 <c>SpanNm / 2 &lt; CenterWavelengthNm</c>。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="centerWavelengthNm">扫描中心波长，单位 nm（必须为有限正数）。</param>
    /// <param name="spanNm">扫描波长跨度，单位 nm（必须为有限正数，且小于两倍中心波长）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentException">计算得到的扫描起始波长小于等于 0。</exception>
    /// <exception cref="ArgumentOutOfRangeException">波长或跨度不是有限正数。</exception>
    public static Task SetWavelengthWindowAsync(
        this ISpectrometer spectrometer,
        double centerWavelengthNm,
        double spanNm,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            CenterWavelengthNm = centerWavelengthNm,
            SpanNm = spanNm,
            Analysis = null
        }, options);
    }

    /// <summary>在单次会话事务内成对设置起始波长与终止波长（nm），其余参数与分析模式保持不变。</summary>
    /// <remarks>驱动内部会按型号协议自动处理起止波长的写入顺序（如横河系在跨区间切换时先调整 STOP 或 START 以防止设备报范围倒挂错）。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="startWavelengthNm">扫描起始波长，单位 nm（必须为有限正数）。</param>
    /// <param name="stopWavelengthNm">扫描终止波长，单位 nm（必须严格大于 <paramref name="startWavelengthNm"/>）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="stopWavelengthNm"/> 小于或等于 <paramref name="startWavelengthNm"/>。</exception>
    /// <exception cref="ArgumentOutOfRangeException">波长参数不是有限正数。</exception>
    public static Task SetWavelengthRangeAsync(
        this ISpectrometer spectrometer,
        double startWavelengthNm,
        double stopWavelengthNm,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            StartWavelengthNm = startWavelengthNm,
            StopWavelengthNm = stopWavelengthNm,
            Analysis = null
        }, options);
    }

    #endregion

    #region 常用采集参数增量调整

    /// <summary>仅更新波长分辨率（nm），其余参数与分析模式保持不变。</summary>
    /// <remarks>请确保传入值符合 <see cref="ISpectrometer.Capabilities"/> 中 <c>SupportedResolutions</c> 支持的档位。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="resolutionNm">波长分辨率，单位 nm（必须为有限正数）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="resolutionNm"/> 不是有限正数。</exception>
    public static Task SetResolutionAsync(
        this ISpectrometer spectrometer,
        double resolutionNm,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            ResolutionNm = resolutionNm,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新功率显示纵轴的参考电平（dBm），其余参数与分析模式保持不变。</summary>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="referenceLevelDbm">参考电平，单位 dBm（必须为有限数值）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="referenceLevelDbm"/> 不是有限数值。</exception>
    public static Task SetReferenceLevelAsync(
        this ISpectrometer spectrometer,
        double referenceLevelDbm,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            ReferenceLevelDbm = referenceLevelDbm,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新功率显示纵轴的对数刻度（dB/div），其余参数与分析模式保持不变。</summary>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="levelScaleDbPerDivision">每格刻度值，单位 dB/div（必须为有限正数）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="levelScaleDbPerDivision"/> 不是有限正数。</exception>
    public static Task SetLevelScaleAsync(
        this ISpectrometer spectrometer,
        double levelScaleDbPerDivision,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            LevelScaleDbPerDivision = levelScaleDbPerDivision,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新单次扫描的采样点数，其余参数与分析模式保持不变。</summary>
    /// <remarks>传入 0 表示启用自动采样点数（仅适用于 <see cref="SpectrometerCapabilities.SupportsAutoSampleCount"/> 为 true 的型号）；MS9740 须使用 <see cref="SpectrometerCapabilities.SupportedSampleCounts"/> 内的固定档位。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="sampleCount">采样点数（0 表示自动点数，或至少为 2 的正整数）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sampleCount"/> 小于 0、等于 1 或不在型号支持档位内。</exception>
    public static Task SetSampleCountAsync(
        this ISpectrometer spectrometer,
        int sampleCount,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            SampleCount = sampleCount,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新扫描平均次数，其余参数与分析模式保持不变。</summary>
    /// <remarks>对于 MS9740，传入 1 会自动转换为关闭平均（<c>AVT OFF</c>）。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="averageCount">平均次数（必须大于 0）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="averageCount"/> 小于或等于 0。</exception>
    public static Task SetAverageCountAsync(
        this ISpectrometer spectrometer,
        int averageCount,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            AverageCount = averageCount,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新横河系光谱仪的灵敏度档位，其余参数与分析模式保持不变。</summary>
    /// <remarks>适用于 AQ6370、CY6362D 与 AE8600 系列；MS9740 不使用灵敏度枚举，请改用 <see cref="SetVideoBandwidthAsync"/>。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="sensitivity">目标灵敏度档位。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sensitivity"/> 不是有效枚举成员。</exception>
    /// <exception cref="NotSupportedException">当前型号（例如 MS9740）不支持通过灵敏度枚举配置。</exception>
    public static Task SetSensitivityAsync(
        this ISpectrometer spectrometer,
        SpectrumSensitivity sensitivity,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            Sensitivity = sensitivity,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新安立 MS9740 系列的视频带宽（VBW，Hz），其余参数与分析模式保持不变。</summary>
    /// <remarks>仅适用于 MS9740 系列，且必须属于 <see cref="SpectrometerCapabilities.SupportedVideoBandwidthsHz"/> 档位；AQ6370 / CY6362D / AE8600 请改用 <see cref="SetSensitivityAsync"/>。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="videoBandwidthHz">目标视频带宽，单位 Hz。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="videoBandwidthHz"/> 小于等于 0 或不在型号支持的档位内。</exception>
    /// <exception cref="NotSupportedException">当前型号不支持通过视频带宽配置灵敏度。</exception>
    public static Task SetVideoBandwidthAsync(
        this ISpectrometer spectrometer,
        int videoBandwidthHz,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            VideoBandwidthHz = videoBandwidthHz,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新扫描速度档位，其余参数与分析模式保持不变。</summary>
    /// <remarks>适用于 AQ6370、CY6362D 与 AE8600 系列；MS9740 不支持速度档位。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="sweepSpeed">目标扫描速度（标准 1x 或双倍 2x）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sweepSpeed"/> 不是有效枚举成员。</exception>
    /// <exception cref="NotSupportedException">当前型号（例如 MS9740）不支持设置扫描速度。</exception>
    public static Task SetSweepSpeedAsync(
        this ISpectrometer spectrometer,
        SpectrumSweepSpeed sweepSpeed,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            SweepSpeed = sweepSpeed,
            Analysis = null
        }, options);
    }

    /// <summary>仅更新波长换算基准介质（空气或真空），其余参数与分析模式保持不变。</summary>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="medium">波长介质基准（<see cref="SpectrumMedium.Air"/> 或 <see cref="SpectrumMedium.Vacuum"/>）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="medium"/> 不是有效枚举成员。</exception>
    public static Task SetMediumAsync(
        this ISpectrometer spectrometer,
        SpectrumMedium medium,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            Medium = medium,
            Analysis = null
        }, options);
    }

    #endregion

    #region 单事务逐点快捷扫描

    /// <summary>完全沿用仪器当前扫描参数直接执行一次单次扫描，并返回 A 轨迹与可选分析结果。</summary>
    /// <remarks>
    /// 本方法不会向仪器重发任何扫描参数设置命令（中心波长、Span、分辨率、灵敏度等全部沿用仪器当前状态）。
    /// 当 <paramref name="analysis"/> 为 null 时仅采集原始轨迹（等同于 <see cref="SpectrumSweepSettings.KeepCurrent"/>）。
    /// </remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="analysis">本次扫描要执行的分析设置；传入 null 表示仅读取 A 轨迹。</param>
    /// <param name="options">整个扫描事务的超时、取消令牌和响应上限（默认超时 60 秒）。</param>
    /// <returns>本次扫描的 A 轨迹及可选分析结果。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    public static Task<SpectrumMeasurement> SweepCurrentAsync(
        this ISpectrometer spectrometer,
        SpectrumAnalysisSettings? analysis = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.SweepAsync(new SpectrumSweepSettings
        {
            Analysis = analysis
        }, options);
    }

    /// <summary>在单次会话事务内仅更新中心波长与跨度并立即完成一次扫描，保留其余仪器参数。</summary>
    /// <remarks>
    /// 逐点测试（例如扫描不同通道或不同波长器件）的最常用入口：
    /// 在测试批次开始时用 <see cref="ISpectrometer.ConfigureAsync"/> 设定公共参数后，每个测试点只需调用本方法即可原子完成“切换窗口 → 单次扫描 → 等待结束 → 读回曲线与分析”，无需重复初始化或重发全部参数。
    /// </remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="centerWavelengthNm">本次扫描中心波长，单位 nm。</param>
    /// <param name="spanNm">本次扫描波长跨度，单位 nm。</param>
    /// <param name="analysis">本次扫描执行的分析设置；传入 null 时仅采集曲线（不会覆盖分析模式，也不读回分析指标）。</param>
    /// <param name="options">整个扫描事务的超时、取消令牌和响应上限（默认超时 60 秒）。</param>
    /// <returns>同次扫描的 A 轨迹及可选分析结果。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentException">窗口参数或分析参数无效。</exception>
    public static Task<SpectrumMeasurement> SweepWindowAsync(
        this ISpectrometer spectrometer,
        double centerWavelengthNm,
        double spanNm,
        SpectrumAnalysisSettings? analysis = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.SweepAsync(new SpectrumSweepSettings
        {
            CenterWavelengthNm = centerWavelengthNm,
            SpanNm = spanNm,
            Analysis = analysis
        }, options);
    }

    /// <summary>在单次会话事务内仅更新起止波长并立即完成一次扫描，保留其余仪器参数。</summary>
    /// <remarks>适用于按起止波长区间逐点测试的场景，保证配置、扫描、读回在同一会话锁下原子完成。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="startWavelengthNm">扫描起始波长，单位 nm。</param>
    /// <param name="stopWavelengthNm">扫描终止波长，单位 nm（必须大于 <paramref name="startWavelengthNm"/>）。</param>
    /// <param name="analysis">本次扫描执行的分析设置；传入 null 时仅采集曲线。</param>
    /// <param name="options">整个扫描事务的超时、取消令牌和响应上限（默认超时 60 秒）。</param>
    /// <returns>同次扫描的 A 轨迹及可选分析结果。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="ArgumentException">起止波长或分析参数无效。</exception>
    public static Task<SpectrumMeasurement> SweepRangeAsync(
        this ISpectrometer spectrometer,
        double startWavelengthNm,
        double stopWavelengthNm,
        SpectrumAnalysisSettings? analysis = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.SweepAsync(new SpectrumSweepSettings
        {
            StartWavelengthNm = startWavelengthNm,
            StopWavelengthNm = stopWavelengthNm,
            Analysis = analysis
        }, options);
    }

    /// <summary>执行一次仅采集 A 轨迹的扫描并直接返回 <see cref="SpectrumTrace"/>（跳过分析命令与分析读回）。</summary>
    /// <remarks>当调用方只需要原始光谱曲线并在上位机自行计算指标时，使用本方法可减少分析通信开销。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="settings">可选扫描参数；省略时沿用仪器当前全部设置。即使传入对象带有 <c>Analysis</c>，本方法也会忽略并强制只采集轨迹。</param>
    /// <param name="options">整个扫描事务的超时、取消令牌和响应上限（默认超时 60 秒）。</param>
    /// <returns>本次扫描的 A 轨迹（波长单位 nm，功率单位 dBm）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    public static async Task<SpectrumTrace> SweepTraceAsync(
        this ISpectrometer spectrometer,
        SpectrumSweepSettings? settings = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        var effectiveSettings = settings is null
            ? SpectrumSweepSettings.KeepCurrent
            : settings with { Analysis = null };
        var measurement = await spectrometer.SweepAsync(effectiveSettings, options).ConfigureAwait(false);
        return measurement.Trace;
    }

    #endregion

    #region 分析模式配置与便捷读取

    /// <summary>仅写入光谱分析模式及分析参数（不发送任何扫描参数配置命令）。</summary>
    /// <remarks>适合在多点扫描前预先设置一次分析模式（如 DFB 或 FP）与谱宽阈值，或在不触发新扫描的情况下切换分析参数。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="settings">要写入的分析模式与参数。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>表示异步配置完成的任务。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 或 <paramref name="settings"/> 为 null。</exception>
    /// <exception cref="NotSupportedException">当前型号不支持所提供的分析参数（例如横河系传入了 <c>SmsrSearchResolutionDb</c>）。</exception>
    public static Task ConfigureAnalysisAsync(
        this ISpectrometer spectrometer,
        SpectrumAnalysisSettings settings,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        ArgumentNullException.ThrowIfNull(settings);
        return spectrometer.ConfigureAsync(new SpectrumSweepSettings
        {
            Analysis = settings
        }, options);
    }

    /// <summary>使用 DFB 模式分析当前仪器中已有的 A 轨迹并读取结果。</summary>
    /// <remarks>不会重新触发扫描；参数为 null 时沿用仪器当前分析阈值。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="widthThresholdDb">谱宽阈值（dB），省略时沿用设备设置。</param>
    /// <param name="smsrMaskNm">横河系（AQ6370 / CY6362D / AE8600）使用的 SMSR 掩蔽宽度（nm）。</param>
    /// <param name="smsrSearchResolutionDb">安立 MS9740 使用的 SMSR 搜索分辨率（dB）。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>DFB 分析指标及原始响应数据。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    /// <exception cref="NotSupportedException">向不支持对应 SMSR 参数格式的型号传入了不兼容参数。</exception>
    public static Task<SpectrumAnalysisResult> ReadDfbAnalysisAsync(
        this ISpectrometer spectrometer,
        double? widthThresholdDb = null,
        double? smsrMaskNm = null,
        double? smsrSearchResolutionDb = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ReadAnalysisAsync(
            SpectrumAnalysisSettings.Dfb(widthThresholdDb, smsrMaskNm, smsrSearchResolutionDb),
            options);
    }

    /// <summary>使用法布里–珀罗（FP）模式分析当前仪器中已有的 A 轨迹并读取结果。</summary>
    /// <remarks>不会重新触发扫描；参数为 null 时沿用仪器当前谱宽阈值。</remarks>
    /// <param name="spectrometer">目标光谱仪驱动实例。</param>
    /// <param name="widthThresholdDb">谱宽阈值（dB），省略时沿用设备设置。</param>
    /// <param name="options">可选的超时、取消令牌和响应字节上限配置。</param>
    /// <returns>FP 分析指标及原始响应数据。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spectrometer"/> 为 null。</exception>
    public static Task<SpectrumAnalysisResult> ReadFabryPerotAnalysisAsync(
        this ISpectrometer spectrometer,
        double? widthThresholdDb = null,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spectrometer);
        return spectrometer.ReadAnalysisAsync(
            SpectrumAnalysisSettings.FabryPerot(widthThresholdDb),
            options);
    }

    #endregion
}
