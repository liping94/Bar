using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Implements;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument;

/// <summary>提供源表（SMU）能力查询、按型号创建以及基于 <c>*IDN?</c> 的自动探测入口。</summary>
public static class SourceMeterFactory
{
    /// <summary>当前类库内置支持的所有源表型号能力列表。</summary>
    public static IReadOnlyList<SourceMeterCapabilities> SupportedModels { get; } = Array.AsReadOnly([
        Keithley2601B.ModelCapabilities,
        Keithley2602B.ModelCapabilities,
        Keithley2601BPulse.ModelCapabilities,
        Pss13041.ModelCapabilities,
        Pss13042.ModelCapabilities,
        Pss13043.ModelCapabilities
    ]);

    /// <summary>查询指定源表型号枚举的能力描述。</summary>
    /// <param name="model">目标源表型号枚举。</param>
    /// <returns>该型号的通道数、连接接口与源测能力描述。</returns>
    public static SourceMeterCapabilities GetCapabilities(SourceMeterModel model) => model switch
    {
        SourceMeterModel.Keithley2601B => Keithley2601B.ModelCapabilities,
        SourceMeterModel.Keithley2602B => Keithley2602B.ModelCapabilities,
        SourceMeterModel.Keithley2601BPulse => Keithley2601BPulse.ModelCapabilities,
        SourceMeterModel.Pss13041 => Pss13041.ModelCapabilities,
        SourceMeterModel.Pss13042 => Pss13042.ModelCapabilities,
        SourceMeterModel.Pss13043 => Pss13043.ModelCapabilities,
        _ => throw new ArgumentOutOfRangeException(nameof(model), "不支持的源表型号。")
    };

    /// <summary>按指定型号与通信配置创建未打开连接的源表驱动实例。</summary>
    /// <param name="model">目标源表型号枚举。</param>
    /// <param name="options">通信连接配置（如 <see cref="LanOption"/>、<see cref="SerialOption"/>、VISA 或 <see cref="CustomCommunicationOption"/>）。</param>
    /// <returns>未打开连接的源表驱动实例。</returns>
    public static ISourceMeter Create(SourceMeterModel model, InstrumentOption options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return model switch
        {
            SourceMeterModel.Keithley2601B => new Keithley2601B(options),
            SourceMeterModel.Keithley2602B => new Keithley2602B(options),
            SourceMeterModel.Keithley2601BPulse => new Keithley2601BPulse(options),
            SourceMeterModel.Pss13041 => new Pss13041(options),
            SourceMeterModel.Pss13042 => new Pss13042(options),
            SourceMeterModel.Pss13043 => new Pss13043(options),
            _ => throw new ArgumentOutOfRangeException(nameof(model), "不支持的源表型号。")
        };
    }

    /// <summary>按稳定型号 ID（如 <c>keithley.2602b</c>）或设备型号名称（如 <c>2601B-PULSE</c>、<c>PSS 13041</c>）创建驱动实例。</summary>
    /// <param name="modelIdOrName">稳定型号 ID 或型号名称。</param>
    /// <param name="options">通信连接配置。</param>
    /// <returns>未打开连接的源表驱动实例。</returns>
    public static ISourceMeter Create(string modelIdOrName, InstrumentOption options)
    {
        if (string.IsNullOrWhiteSpace(modelIdOrName))
            throw new ArgumentException("源表型号标识或名称不能为空。", nameof(modelIdOrName));
        ArgumentNullException.ThrowIfNull(options);
        return Create(ParseModel(modelIdOrName), options);
    }

    /// <summary>使用 TCP/LAN 配置快捷创建源表驱动实例（不主动打开连接）。</summary>
    /// <param name="model">目标源表型号枚举。</param>
    /// <param name="ipAddress">设备 IP 地址或主机名。</param>
    /// <param name="port">设备通信端口（如 Keithley 默认常见 5025）。</param>
    /// <param name="timeoutMs">默认读写超时，单位 ms，默认 3000。</param>
    /// <param name="deadSocketTerminationPort">可选 DST 端口；未指定且为 Keithley 2600B 默认端口 5025 时自动使用 5030。</param>
    public static ISourceMeter CreateTcp(
        SourceMeterModel model,
        string ipAddress,
        int port,
        int timeoutMs = 3000,
        int? deadSocketTerminationPort = null)
    {
        var dstPort = deadSocketTerminationPort ?? (IsKeithley2600B(model) && port == Keithley2600BSourceMeterBase.DefaultLanPort
            ? Keithley2600BSourceMeterBase.DefaultDeadSocketTerminationPort
            : null);
        return Create(model, new LanOption
        {
            IpAddress = ipAddress,
            Port = port,
            Timeout = timeoutMs,
            DeadSocketTerminationPort = dstPort
        });
    }

    private static bool IsKeithley2600B(SourceMeterModel model)
        => model is SourceMeterModel.Keithley2601B or SourceMeterModel.Keithley2602B or SourceMeterModel.Keithley2601BPulse;

    /// <summary>使用 Windows COM 串口配置快捷创建源表驱动实例（不主动打开连接）。</summary>
    /// <param name="model">目标源表型号枚举。</param>
    /// <param name="portName">串口名称，例如 <c>COM1</c>。</param>
    /// <param name="baudRate">波特率，默认 9600。</param>
    /// <param name="timeoutMs">默认读写超时，单位 ms，默认 3000。</param>
    public static ISourceMeter CreateSerial(SourceMeterModel model, string portName, int baudRate = 9600, int timeoutMs = 3000)
        => Create(model, new SerialOption
        {
            PortName = portName,
            BaudRate = baudRate,
            Timeout = timeoutMs
        });

    /// <summary>自动连接源表、发送 <c>*IDN?</c> 识别型号，并返回已完成连接与身份核对的驱动实例。</summary>
    /// <param name="options">连接配置，必须允许新建/重建底层通信通道（<see cref="InstrumentOption.CanRecreateCommunication"/> 为 true）。</param>
    /// <param name="commandOptions">探测与初始化阶段的超时及取消配置。</param>
    /// <param name="traceHandler">可选的命令收发跟踪回调（同时覆盖探测和正式驱动阶段）。</param>
    /// <returns>已打开并完成 <see cref="ISourceMeter.InitializeAsync"/> 的源表驱动。</returns>
    public static async Task<ISourceMeter> ConnectAndDetectAsync(
        InstrumentOption options,
        CommandOptions? commandOptions = null,
        Action<InstrumentTraceEvent>? traceHandler = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.CanRecreateCommunication)
            throw new ArgumentException("当前通信配置不允许重复创建连接，请直接使用 Create(model, options) 创建对应型号驱动。", nameof(options));

        SourceMeterModel detectedModel;
        using (var probe = new IdentityProbeInstrument(options))
        {
            probe.TraceHandler = traceHandler;
            var cancellation = commandOptions?.CancellationToken ?? default;
            await Task.Run(probe.Open, cancellation).ConfigureAwait(false);
            var identity = await Task.Run(() => probe.Query("*IDN?", commandOptions).Trim(), cancellation).ConfigureAwait(false);
            detectedModel = ParseIdentityModel(identity);
        }

        var driver = Create(detectedModel, options);
        driver.TraceHandler = traceHandler;
        try
        {
            await driver.OpenAsync(commandOptions?.CancellationToken ?? default).ConfigureAwait(false);
            await driver.InitializeAsync(commandOptions).ConfigureAwait(false);
            return driver;
        }
        catch
        {
            await driver.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static SourceMeterModel ParseIdentityModel(string identity)
    {
        var fields = identity.Split(',');
        var modelField = fields.Length >= 2 ? fields[1].Trim() : identity;
        var text = modelField.ToUpperInvariant();
        if (text.Contains("2601B-PULSE", StringComparison.Ordinal)) return SourceMeterModel.Keithley2601BPulse;
        if (text.Contains("2601B", StringComparison.Ordinal)) return SourceMeterModel.Keithley2601B;
        if (text.Contains("2602B", StringComparison.Ordinal)) return SourceMeterModel.Keithley2602B;
        if (text.Contains("13041", StringComparison.Ordinal)) return SourceMeterModel.Pss13041;
        if (text.Contains("13042", StringComparison.Ordinal)) return SourceMeterModel.Pss13042;
        if (text.Contains("13043", StringComparison.Ordinal)) return SourceMeterModel.Pss13043;
        throw new NotSupportedException($"无法从设备身份识别源表型号：{identity}");
    }

    private static SourceMeterModel ParseModel(string modelIdOrName)
    {
        var normalized = modelIdOrName.Trim().ToUpperInvariant();
        return normalized switch
        {
            "KEITHLEY.2601B" or "KEITHLEY 2601B" or "2601B" => SourceMeterModel.Keithley2601B,
            "KEITHLEY.2602B" or "KEITHLEY 2602B" or "2602B" => SourceMeterModel.Keithley2602B,
            "KEITHLEY.2601B-PULSE" or "KEITHLEY 2601B-PULSE" or "2601B-PULSE" => SourceMeterModel.Keithley2601BPulse,
            "PSS.13041" or "PSS 13041" or "SM13041" or "13041" => SourceMeterModel.Pss13041,
            "PSS.13042" or "PSS 13042" or "SM13042" or "13042" => SourceMeterModel.Pss13042,
            "PSS.13043" or "PSS 13043" or "SM13043" or "13043" => SourceMeterModel.Pss13043,
            _ => throw new NotSupportedException($"未识别或暂不支持的源表型号：{modelIdOrName}。")
        };
    }

    private sealed class IdentityProbeInstrument(InstrumentOption options) : InstrumentBase(options);
}
