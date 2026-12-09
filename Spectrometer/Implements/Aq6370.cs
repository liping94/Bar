using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Spectrometer.Enums;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>Yokogawa AQ6370 系列驱动，独立实现本系列的命令和响应协议。</summary>
[HardwareModel("spectrometer.aq6370", "AQ6370 / B / C / D / E",
    SupportedConnectionModes = [InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11
    ])]
public sealed class Aq6370 : SpectrometerBase
{
    /// <summary>驱动支持的分辨率档位（nm）。</summary>
    public static IReadOnlyList<double> SupportedResolutionsNm { get; } =
        Array.AsReadOnly([0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0]);

    /// <summary>AQ6370 系列驱动能力描述。</summary>
    public static SpectrometerCapabilities ModelCapabilities { get; } =
        SpectrometerCapabilities.ForDriver<Aq6370>(SpectrometerModel.Aq6370) with
        {
            SupportedAnalysisModes = Array.AsReadOnly([SpectrumAnalysisMode.Dfb, SpectrumAnalysisMode.FabryPerot]),
            SupportedResolutions = SupportedResolutionsNm,
            SupportedSensitivities = Array.AsReadOnly(Enum.GetValues<SpectrumSensitivity>()),
            SupportsAutoSampleCount = true,
            SupportsSweepSpeed = true,
            SupportsSmoothingSwitch = true,
            UsesSmsrMask = true
        };

    /// <summary>使用 AQ6370 系列自己的远控命令实现。</summary>
    /// <param name="options">设备连接方式及对应的地址参数。</param>
    public Aq6370(InstrumentOption options) : base(options) { }

    /// <inheritdoc />
    public override SpectrometerCapabilities Capabilities => ModelCapabilities;

    /// <summary>TCP 命令以 CRLF 结束，其他连接沿用基类终止符。</summary>
    protected override string CommandTerminator => ConnectionMode == InstrumentConnectionMode.Tcp ? "\r\n" : base.CommandTerminator;

    /// <inheritdoc />
    protected override void ValidateIdentity(string model)
    {
        if (model.ToUpperInvariant() is not ("AQ6360" or "AQ6370" or "AQ6370B" or "AQ6370C" or "AQ6370D" or "AQ6370E"))
            throw new InvalidDataException($"配置的光谱仪为 AQ6370 系列，实际设备为 {model}。");
    }

    /// <inheritdoc />
    protected override void PrepareSessionCore() => PrepareSocketSession();

    /// <inheritdoc />
    protected override void InitializeProtocolCore()
    {
        Execute(":FORMat:DATA ASCii");
        Execute(":UNIT:X WAVelength");
        Execute(":DISPlay:TRACe:Y1:SPACing LOG");
        Execute(":DISPlay:TRACe:Y1:UNIT DBM");
        Execute(":TRACe:ATTRibute:TRA WRITe");
    }

    /// <inheritdoc />
    protected override void ValidateModelSettings(SpectrumSweepSettings settings)
    {
        if (settings.VideoBandwidthHz.HasValue || settings.SmoothingPoints.HasValue)
            throw new NotSupportedException("AQ6370 使用 Sensitivity 和 SmoothingEnabled 设置灵敏度及平滑。");
    }

    /// <inheritdoc />
    protected override void ValidateAnalysis(SpectrumAnalysisSettings settings)
    {
        if (settings.SmsrSearchResolutionDb.HasValue)
            throw new NotSupportedException("AQ6370 使用单位为 nm 的 SmsrMaskNm 设置 SMSR 掩蔽宽度。");
    }

    /// <inheritdoc />
    protected override void ConfigureCore(SpectrumSweepSettings settings)
    {
        Set(":SENSe:WAVelength:CENTer", settings.CenterWavelengthNm, "NM");
        Set(":SENSe:WAVelength:SPAN", settings.SpanNm, "NM");
        if (settings.StartWavelengthNm is { } start && settings.StopWavelengthNm is { } stop)
        {
            var currentStop = SpectrumProtocol.Values(Query(":SENSe:WAVelength:STOP?"));
            if (currentStop.Length != 1 || !double.IsFinite(currentStop[0]) || currentStop[0] <= 0)
                throw new InvalidDataException("AQ6370 返回的当前终止波长无效。");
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
        Set(":SENSe:AVERage:COUNt", settings.AverageCount);
        ConfigureSampleCount(settings.SampleCount);
        if (settings.Sensitivity.HasValue) Execute(":SENSe:SENSe " + SensitivityCommand(settings.Sensitivity.Value));
        if (settings.SmoothingEnabled.HasValue) Execute(":SENSe:SETTing:SMOothing " + (settings.SmoothingEnabled.Value ? "ON" : "OFF"));
        if (settings.Medium.HasValue) Execute(":SENSe:CORRection:RVELocity:MEDium " + (settings.Medium == SpectrumMedium.Air ? "AIR" : "VACUUM"));
        if (settings.SweepSpeed.HasValue) Execute(":SENSe:SWEep:SPEed " + (settings.SweepSpeed == SpectrumSweepSpeed.Normal ? "1x" : "2x"));
        if (settings.Analysis is not null) ConfigureAnalysisCore(settings.Analysis);
    }

    /// <inheritdoc />
    protected override void ConfigureAnalysisCore(SpectrumAnalysisSettings settings)
    {
        var category = settings.Mode == SpectrumAnalysisMode.Dfb ? "DFBLD" : "FPLD";
        Execute(":CALCulate:CATegory " + category);
        if (settings.WidthThresholdDb.HasValue)
            Execute($":CALCULATE:PARAMETER:{category} SWIDTH,TH,{SpectrumProtocol.Number(settings.WidthThresholdDb.Value)}dB");
        if (settings.SmsrMaskNm.HasValue)
            Execute($":CALCULATE:PARAMETER:DFBLD SMSR,SMASK,{SpectrumProtocol.Number(settings.SmsrMaskNm.Value)}nm");
    }

    /// <inheritdoc />
    protected override void StartSweepCore()
    {
        Execute(":TRACe:STATe:TRA ON");
        Execute(":INITiate:SMODe SINGle");
        Execute("INITiate");
    }

    /// <inheritdoc />
    protected override bool IsSweepCompleteCore()
        => (SpectrumProtocol.Integer(Query(":stat:oper:even?")) & 1) != 0;

    /// <inheritdoc />
    protected override SpectrumTrace ReadSpectrumCore()
    {
        var countResponse = Query(":TRACE:DATA:SNUMber? TRA");
        var count = SpectrumProtocol.PointCount(SpectrumProtocol.Integer(countResponse));
        var xResponse = Query(":TRACE:DATA:X? TRA");
        var wavelengths = SpectrumProtocol.Values(xResponse);
        if (wavelengths.Length != count) throw new InvalidDataException("AQ6370 X 轴与设备声明的点数不一致。");
        var yResponse = Query(":TRACE:DATA:Y? TRA");
        var powers = SpectrumProtocol.Values(yResponse);
        for (var index = 0; index < wavelengths.Length; index++) wavelengths[index] *= 1e9;
        return SpectrumProtocol.Trace(wavelengths, powers, countResponse, xResponse, yResponse);
    }

    /// <inheritdoc />
    /// <remarks>原版 AQ6370 的 DFB 使用通用结果查询，后续型号使用 DFB 专用查询。</remarks>
    protected override SpectrumAnalysisResult ReadAnalysisCore(SpectrumAnalysisSettings settings)
    {
        Execute(":TRACe:ACTive TRA");
        Execute(":CALCulate:IMMediate");
        var legacyDfb = string.Equals(ModelName, "AQ6370", StringComparison.OrdinalIgnoreCase);
        var query = settings.Mode == SpectrumAnalysisMode.Dfb && !legacyDfb ? ":CALCulate:DATA:DFBLD?" : ":CALCulate:DATA?";
        var response = Query(query);
        var values = SpectrumProtocol.Values(response);
        var expected = settings.Mode == SpectrumAnalysisMode.FabryPerot ? 6 : legacyDfb ? 5 : 12;
        if (values.Length != expected) throw new InvalidDataException($"AQ6370 分析返回 {values.Length} 项，当前协议要求 {expected} 项。");
        var result = new SpectrumAnalysisResult(settings.Mode, response, Array.AsReadOnly(values));
        if (settings.Mode == SpectrumAnalysisMode.FabryPerot)
            return result with {
                SpectralWidthNm = SpectrumProtocol.Metric(values[0], 1e9), PeakWavelengthNm = SpectrumProtocol.Metric(values[1], 1e9),
                PeakPowerDbm = SpectrumProtocol.Metric(values[2]), CenterWavelengthNm = SpectrumProtocol.Metric(values[3], 1e9),
                TotalPowerDbm = SpectrumProtocol.Metric(values[4]), ModeCount = SpectrumProtocol.Metric(values[5]) };
        if (legacyDfb)
            return result with {
                SpectralWidthNm = SpectrumProtocol.Metric(values[0], 1e9), PeakWavelengthNm = SpectrumProtocol.Metric(values[1], 1e9),
                PeakPowerDbm = SpectrumProtocol.Metric(values[2]), ModeOffsetNm = SpectrumProtocol.Metric(values[3], 1e9),
                SmsrDb = SpectrumProtocol.Metric(values[4]) };
        return result with {
            PeakWavelengthNm = SpectrumProtocol.Metric(values[0], 1e9), PeakPowerDbm = SpectrumProtocol.Metric(values[1]),
            CenterWavelengthNm = SpectrumProtocol.Metric(values[2], 1e9), SpectralWidthNm = SpectrumProtocol.Metric(values[3], 1e9),
            LeftSmsrDb = SpectrumProtocol.Metric(values[4]), RightSmsrDb = SpectrumProtocol.Metric(values[5]),
            LeftModeOffsetNm = SpectrumProtocol.Metric(values[6], 1e9), RightModeOffsetNm = SpectrumProtocol.Metric(values[7], 1e9),
            SignalToNoiseRatioDb = SpectrumProtocol.Metric(values[8]), TotalPowerDbm = SpectrumProtocol.Metric(values[9]),
            RmsWidthNm = SpectrumProtocol.Metric(values[10], 1e9), Krms = SpectrumProtocol.Metric(values[11]) };
    }

    private void PrepareSocketSession()
    {
        if (ConnectionMode != InstrumentConnectionMode.Tcp) return;
        const string command = "open \"anonymous\"";
        var response = Query(command).Trim().TrimEnd('.');
        if (response.Equals("READY", StringComparison.OrdinalIgnoreCase)) return;
        if (!response.Equals("AUTHENTICATE CRAM-MD5", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"AQ6370 匿名握手失败，响应为 {response}。");
        response = Query(command).Trim().TrimEnd('.');
        if (!response.Equals("READY", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"AQ6370 未接受匿名口令，响应为 {response}。");
    }

    private void ConfigureSampleCount(int? count)
    {
        if (!count.HasValue) return;
        Execute(count == 0 ? ":SENSe:SWEep:POINts:AUTO ON" : ":SENSe:SWEep:POINts " + count.Value);
    }

    private void Set(string command, double? value, string unit = "")
    {
        if (value.HasValue) Execute(command + " " + SpectrumProtocol.Number(value.Value) + unit);
    }

    private static string SensitivityCommand(SpectrumSensitivity sensitivity) => sensitivity switch
    {
        SpectrumSensitivity.NormalHold => "NHLD", SpectrumSensitivity.NormalAuto => "NAUT", SpectrumSensitivity.Mid => "MID",
        SpectrumSensitivity.High1 => "HIGH1", SpectrumSensitivity.High2 => "HIGH2", SpectrumSensitivity.High3 => "HIGH3",
        SpectrumSensitivity.Normal => "NORMAL", _ => throw new ArgumentOutOfRangeException(nameof(sensitivity))
    };
}
