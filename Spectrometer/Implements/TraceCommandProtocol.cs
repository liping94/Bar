using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Enums;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>封装 AQ6370、CY6362D 和 AE8600 共用的远控会话、扫描命令和轨迹响应。</summary>
/// <remarks>在 <see cref="SpectrometerBase"/> 建立的会话事务内读写，沿用同一会话锁和超时预算。</remarks>
internal sealed class TraceCommandProtocol
{
    private readonly IInstrument _instrument;
    private readonly string _averageCommand;
    private readonly string _powerQuery;

    /// <summary>为型号驱动绑定通用命令，并允许指定该型号的命令差异。</summary>
    /// <param name="instrument">负责发送命令和读取响应的仪器。</param>
    /// <param name="averageCommand">写入平均次数的设备命令。</param>
    /// <param name="powerQuery">读取轨迹功率数组的设备查询。</param>
    public TraceCommandProtocol(IInstrument instrument, string averageCommand = ":SENSe:AVERage:COUNt",
        string powerQuery = ":TRACE:DATA:Y? TRA")
    {
        _instrument = instrument;
        _averageCommand = averageCommand;
        _powerQuery = powerQuery;
    }

    /// <summary>为 TCP Socket 完成匿名握手，收到 READY 后才进入常规命令会话。</summary>
    public void PrepareSession(InstrumentConnectionMode connectionMode)
    {
        if (connectionMode != InstrumentConnectionMode.Tcp) return;
        const string anonymous = "open \"anonymous\"";
        var response = Query(anonymous).Trim().TrimEnd('.');
        if (response.Equals("READY", StringComparison.OrdinalIgnoreCase)) return;
        if (!response.Equals("AUTHENTICATE CRAM-MD5", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"光谱仪匿名握手失败，响应为 {response}。");
        // 原中间层用同一行作匿名口令。第二次响应为 READY 后才允许发仪器命令。
        response = Query(anonymous).Trim().TrimEnd('.');
        if (!response.Equals("READY", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"光谱仪未接受匿名口令，响应为 {response}。");
    }

    /// <summary>设置 ASCII 输出、波长横轴和 dBm 功率纵轴，将 A 轨迹设为可写。</summary>
    public void Initialize()
    {
        Execute(":FORMat:DATA ASCii");
        Execute(":UNIT:X WAVelength");
        Execute(":DISPlay:TRACe:Y1:SPACing LOG");
        Execute(":DISPlay:TRACe:Y1:UNIT DBM");
        Execute(":TRACe:ATTRibute:TRA WRITe");
    }

    /// <summary>校验本组驱动支持的扫描参数。灵敏度使用档位，平滑使用开关。</summary>
    public static void ValidateSweepSettings(SpectrumSweepSettings settings)
    {
        if (settings.VideoBandwidthHz.HasValue || settings.SmoothingPoints.HasValue)
            throw new NotSupportedException("该型号使用 Sensitivity 和 SmoothingEnabled 设置灵敏度及平滑。");
    }

    /// <summary>校验分析参数。此协议的 SMSR 参数是以 nm 表示的掩蔽宽度。</summary>
    public static void ValidateAnalysisSettings(SpectrumAnalysisSettings settings)
    {
        if (settings.SmsrSearchResolutionDb.HasValue)
            throw new NotSupportedException("该型号使用单位为 nm 的 SmsrMaskNm 设置 SMSR 掩蔽宽度。");
    }

    /// <summary>写入已设置的波长范围、分辨率、显示刻度、采样、滤波与分析参数。</summary>
    public void Configure(SpectrumSweepSettings settings)
    {
        Set(":SENSe:WAVelength:CENTer", settings.CenterWavelengthNm, "NM");
        Set(":SENSe:WAVelength:SPAN", settings.SpanNm, "NM");
        if (settings.StartWavelengthNm is { } start && settings.StopWavelengthNm is { } stop)
        {
            var currentStop = SpectrumProtocol.Values(Query(":SENSe:WAVelength:STOP?"));
            if (currentStop.Length != 1 || !double.IsFinite(currentStop[0]) || currentStop[0] <= 0)
                throw new InvalidDataException("光谱仪返回的当前终止波长无效。");
            // 当前范围在目标范围下方时先拉高终止波长，避免中间状态的起止值交叉。
            if (start >= currentStop[0] * 1e9)
            {
                Set(":SENSe:WAVelength:STOP", stop, "NM");
                Set(":SENSe:WAVelength:STARt", start, "NM");
            }
            else
            {
                Set(":SENSe:WAVelength:STARt", start, "NM");
                Set(":SENSe:WAVelength:STOP", stop, "NM");
            }
        }
        Set(":SENSe:BANDwidth:RESolution", settings.ResolutionNm, "NM");
        Set(":DISPlay:TRACe:Y1:RLEVel", settings.ReferenceLevelDbm, "DBM");
        Set(":DISPlay:TRACe:Y1:PDIVision", settings.LevelScaleDbPerDivision, "DB");
        Set(_averageCommand, settings.AverageCount);
        if (settings.SampleCount.HasValue)
        {
            // 写入固定点数前先退出自动模式，传入 0 时只开启自动模式。
            Execute(":SENSe:SWEep:POINts:AUTO " + (settings.SampleCount == 0 ? "ON" : "OFF"));
            if (settings.SampleCount > 0) Set(":SENSe:SWEep:POINts", settings.SampleCount);
        }
        if (settings.Sensitivity.HasValue)
            Execute(":SENSe:SENSe " + SensitivityCommand(settings.Sensitivity.Value));
        if (settings.SmoothingEnabled.HasValue)
            Execute(":SENSe:SETTing:SMOothing " + (settings.SmoothingEnabled.Value ? "ON" : "OFF"));
        if (settings.Medium.HasValue)
            Execute(":SENSe:CORRection:RVELocity:MEDium " + (settings.Medium == SpectrumMedium.Air ? "AIR" : "VACUUM"));
        if (settings.SweepSpeed.HasValue)
            Execute(":SENSe:SWEep:SPEed " + (settings.SweepSpeed == SpectrumSweepSpeed.Normal ? "1x" : "2x"));
        if (settings.Analysis is not null) ConfigureAnalysis(settings.Analysis);
    }

    /// <summary>选择 DFB 或 FP 分析类别，按需设置谱宽阈值及 DFB 的 SMSR 掩蔽宽度。</summary>
    public void ConfigureAnalysis(SpectrumAnalysisSettings settings)
    {
        var category = settings.Mode == SpectrumAnalysisMode.Dfb ? "DFBLD" : "FPLD";
        Execute(":CALCulate:CATegory " + category);
        if (settings.WidthThresholdDb.HasValue)
            Execute($":CALCULATE:PARAMETER:{category} SWIDTH,TH,{SpectrumProtocol.Number(settings.WidthThresholdDb.Value)}dB");
        if (settings.SmsrMaskNm.HasValue)
            Execute($":CALCULATE:PARAMETER:DFBLD SMSR,SMASK,{SpectrumProtocol.Number(settings.SmsrMaskNm.Value)}nm");
    }

    /// <summary>选中并启用 A 轨迹，清除上一次扫描事件后启动单次扫描。</summary>
    public void StartSweep()
    {
        Execute(":TRACe:STATe:TRA ON");
        Execute(":TRACe:ACTive TRA");
        Execute(":INITiate:SMODe SINGle");
        // 事件寄存器读后清零，启动前先消费上次扫描的完成标记。
        SpectrumProtocol.Integer(Query(":stat:oper:even?"));
        Execute("INITiate");
    }

    /// <summary>读取会清零的操作事件寄存器，检查最低位的扫描完成标志。</summary>
    public bool IsSweepComplete()
        => (SpectrumProtocol.Integer(Query(":stat:oper:even?")) & 1) != 0;

    /// <summary>依次读取 A 轨迹的声明点数、波长和功率，核对轨迹并保留原始响应。</summary>
    public SpectrumTrace ReadSpectrum()
    {
        var countResponse = Query(":TRACE:DATA:SNUMber? TRA");
        var count = SpectrumProtocol.PointCount(SpectrumProtocol.Integer(countResponse));
        var xResponse = Query(":TRACE:DATA:X? TRA");
        var wavelengths = SpectrumProtocol.Values(xResponse);
        if (wavelengths.Length != count) throw new InvalidDataException("光谱 X 轴与设备声明的点数不一致。");
        var yResponse = Query(_powerQuery);
        var powers = SpectrumProtocol.Values(yResponse);
        // 设置命令接收 nm，轨迹 X 响应按 m 返回。转换在驱动层完成。
        for (var index = 0; index < wavelengths.Length; index++) wavelengths[index] *= 1e9;
        return SpectrumProtocol.Trace(wavelengths, powers, countResponse, xResponse, yResponse);
    }

    /// <summary>对当前 A 轨迹执行仪器分析，并按分析模式查询结果。</summary>
    /// <param name="settings">已应用的分析参数。</param>
    /// <param name="legacyDfb">原版 AQ6370 的 DFB 使用通用查询和 5 项响应格式。</param>
    public SpectrumAnalysisResult ReadAnalysis(SpectrumAnalysisSettings settings, bool legacyDfb = false)
    {
        Execute(":TRACe:ACTive TRA");
        Execute(":CALCulate:IMMediate");
        var query = settings.Mode == SpectrumAnalysisMode.Dfb && !legacyDfb
            ? ":CALCulate:DATA:DFBLD?"
            : ":CALCulate:DATA?";
        return ParseAnalysis(Query(query), settings.Mode, legacyDfb);
    }

    /// <summary>先核对响应项数，再按模式映射指标。设备波长类指标从 m 换算为 nm。</summary>
    private static SpectrumAnalysisResult ParseAnalysis(string response, SpectrumAnalysisMode mode, bool legacyDfb)
    {
        var values = SpectrumProtocol.Values(response);
        var expected = mode == SpectrumAnalysisMode.FabryPerot ? 6 : legacyDfb ? 5 : 12;
        if (values.Length != expected)
            throw new InvalidDataException($"光谱分析返回 {values.Length} 项，当前协议要求 {expected} 项。");
        var result = new SpectrumAnalysisResult(mode, response, Array.AsReadOnly(values));
        if (mode == SpectrumAnalysisMode.FabryPerot)
            return result with
            {
                SpectralWidthNm = SpectrumProtocol.Metric(values[0], 1e9),
                PeakWavelengthNm = SpectrumProtocol.Metric(values[1], 1e9),
                PeakPowerDbm = SpectrumProtocol.Metric(values[2]),
                CenterWavelengthNm = SpectrumProtocol.Metric(values[3], 1e9),
                TotalPowerDbm = SpectrumProtocol.Metric(values[4]),
                ModeCount = SpectrumProtocol.Metric(values[5])
            };
        if (legacyDfb)
            return result with
            {
                SpectralWidthNm = SpectrumProtocol.Metric(values[0], 1e9),
                PeakWavelengthNm = SpectrumProtocol.Metric(values[1], 1e9),
                PeakPowerDbm = SpectrumProtocol.Metric(values[2]),
                ModeOffsetNm = SpectrumProtocol.Metric(values[3], 1e9),
                SmsrDb = SpectrumProtocol.Metric(values[4])
            };
        return result with
        {
            PeakWavelengthNm = SpectrumProtocol.Metric(values[0], 1e9),
            PeakPowerDbm = SpectrumProtocol.Metric(values[1]),
            CenterWavelengthNm = SpectrumProtocol.Metric(values[2], 1e9),
            SpectralWidthNm = SpectrumProtocol.Metric(values[3], 1e9),
            LeftSmsrDb = SpectrumProtocol.Metric(values[4]),
            RightSmsrDb = SpectrumProtocol.Metric(values[5]),
            LeftModeOffsetNm = SpectrumProtocol.Metric(values[6], 1e9),
            RightModeOffsetNm = SpectrumProtocol.Metric(values[7], 1e9),
            SignalToNoiseRatioDb = SpectrumProtocol.Metric(values[8]),
            TotalPowerDbm = SpectrumProtocol.Metric(values[9]),
            RmsWidthNm = SpectrumProtocol.Metric(values[10], 1e9)
        };
    }

    private void Execute(string command) => _instrument.Execute(command);

    private string Query(string command) => _instrument.Query(command);

    /// <summary>仅对已设置的数值发送写入命令，并附加协议要求的单位。</summary>
    private void Set(string command, double? value, string unit = "")
    {
        if (value.HasValue) Execute(command + " " + SpectrumProtocol.Number(value.Value) + unit);
    }

    /// <summary>把通用灵敏度枚举转换为设备命令接受的档位标识。</summary>
    private static string SensitivityCommand(SpectrumSensitivity sensitivity) => sensitivity switch
    {
        SpectrumSensitivity.NormalHold => "NHLD",
        SpectrumSensitivity.NormalAuto => "NAUT",
        SpectrumSensitivity.Mid => "MID",
        SpectrumSensitivity.High1 => "HIGH1",
        SpectrumSensitivity.High2 => "HIGH2",
        SpectrumSensitivity.High3 => "HIGH3",
        SpectrumSensitivity.Normal => "NORMAL",
        _ => throw new ArgumentOutOfRangeException(nameof(sensitivity))
    };
}
