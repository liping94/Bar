using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Enums;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>封装 AQ6370、CY6362D 和 AE8600 原驱动共用的轨迹命令与响应格式。</summary>
internal sealed class TraceCommandProtocol
{
    private readonly IInstrument _instrument;
    private readonly string _averageCommand;
    private readonly string _powerQuery;

    public TraceCommandProtocol(IInstrument instrument, string averageCommand = ":SENSe:AVERage:COUNt",
        string powerQuery = ":TRACE:DATA:Y? TRA")
    {
        _instrument = instrument;
        _averageCommand = averageCommand;
        _powerQuery = powerQuery;
    }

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

    public void Initialize()
    {
        Execute(":FORMat:DATA ASCii");
        Execute(":UNIT:X WAVelength");
        Execute(":DISPlay:TRACe:Y1:SPACing LOG");
        Execute(":DISPlay:TRACe:Y1:UNIT DBM");
        Execute(":TRACe:ATTRibute:TRA WRITe");
    }

    public static void ValidateSweepSettings(SpectrumSweepSettings settings)
    {
        if (settings.VideoBandwidthHz.HasValue || settings.SmoothingPoints.HasValue)
            throw new NotSupportedException("该型号使用 Sensitivity 和 SmoothingEnabled 设置灵敏度及平滑。");
    }

    public static void ValidateAnalysisSettings(SpectrumAnalysisSettings settings)
    {
        if (settings.SmsrSearchResolutionDb.HasValue)
            throw new NotSupportedException("该型号使用单位为 nm 的 SmsrMaskNm 设置 SMSR 掩蔽宽度。");
    }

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

    public void ConfigureAnalysis(SpectrumAnalysisSettings settings)
    {
        var category = settings.Mode == SpectrumAnalysisMode.Dfb ? "DFBLD" : "FPLD";
        Execute(":CALCulate:CATegory " + category);
        if (settings.WidthThresholdDb.HasValue)
            Execute($":CALCULATE:PARAMETER:{category} SWIDTH,TH,{SpectrumProtocol.Number(settings.WidthThresholdDb.Value)}dB");
        if (settings.SmsrMaskNm.HasValue)
            Execute($":CALCULATE:PARAMETER:DFBLD SMSR,SMASK,{SpectrumProtocol.Number(settings.SmsrMaskNm.Value)}nm");
    }

    public void StartSweep()
    {
        Execute(":TRACe:STATe:TRA ON");
        Execute(":TRACe:ACTive TRA");
        Execute(":INITiate:SMODe SINGle");
        // 事件寄存器读后清零，启动前先消费上次扫描的完成标记。
        SpectrumProtocol.Integer(Query(":stat:oper:even?"));
        Execute("INITiate");
    }

    public bool IsSweepComplete()
        => (SpectrumProtocol.Integer(Query(":stat:oper:even?")) & 1) != 0;

    public SpectrumTrace ReadSpectrum()
    {
        var countResponse = Query(":TRACE:DATA:SNUMber? TRA");
        var count = SpectrumProtocol.PointCount(SpectrumProtocol.Integer(countResponse));
        var xResponse = Query(":TRACE:DATA:X? TRA");
        var wavelengths = SpectrumProtocol.Values(xResponse);
        if (wavelengths.Length != count) throw new InvalidDataException("光谱 X 轴与设备声明的点数不一致。");
        var yResponse = Query(_powerQuery);
        var powers = SpectrumProtocol.Values(yResponse);
        for (var index = 0; index < wavelengths.Length; index++) wavelengths[index] *= 1e9;
        return SpectrumProtocol.Trace(wavelengths, powers, countResponse, xResponse, yResponse);
    }

    public SpectrumAnalysisResult ReadAnalysis(SpectrumAnalysisSettings settings, bool legacyDfb = false)
    {
        Execute(":TRACe:ACTive TRA");
        Execute(":CALCulate:IMMediate");
        var query = settings.Mode == SpectrumAnalysisMode.Dfb && !legacyDfb
            ? ":CALCulate:DATA:DFBLD?"
            : ":CALCulate:DATA?";
        return ParseAnalysis(Query(query), settings.Mode, legacyDfb);
    }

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

    private void Set(string command, double? value, string unit = "")
    {
        if (value.HasValue) Execute(command + " " + SpectrumProtocol.Number(value.Value) + unit);
    }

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
