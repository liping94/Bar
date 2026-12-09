using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Implements;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument;

/// <summary>提供数字万用表（DMM）能力查询、按型号创建以及基于 <c>*IDN?</c> 的自动探测入口。</summary>
public static class DigitalMultimeterFactory
{
    /// <summary>当前类库内置支持的所有数字万用表型号能力列表。</summary>
    public static IReadOnlyList<DigitalMultimeterCapabilities> SupportedModels { get; } = Array.AsReadOnly([
        KeithleyDmm6500.ModelCapabilities,
        KeithleyDmm7512Module.ModelCapabilities
    ]);

    /// <summary>查询指定万用表型号枚举的能力描述。</summary>
    /// <param name="model">目标数字万用表型号枚举。</param>
    public static DigitalMultimeterCapabilities GetCapabilities(DigitalMultimeterModel model) => model switch
    {
        DigitalMultimeterModel.KeithleyDmm6500 => KeithleyDmm6500.ModelCapabilities,
        DigitalMultimeterModel.KeithleyDmm7512 => KeithleyDmm7512Module.ModelCapabilities,
        _ => throw new ArgumentOutOfRangeException(nameof(model), "不支持的数字万用表型号。")
    };

    /// <summary>按指定型号与通信配置创建未打开连接的单会话数字万用表驱动实例。</summary>
    /// <remarks>若需同时管理 DMM7512 机箱内的两个 IP 模块，请使用 <see cref="CreateDualModuleDmm7512"/>。</remarks>
    /// <param name="model">目标型号枚举。</param>
    /// <param name="options">通信连接配置。</param>
    public static IDigitalMultimeter Create(DigitalMultimeterModel model, InstrumentOption options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return model switch
        {
            DigitalMultimeterModel.KeithleyDmm6500 => new KeithleyDmm6500(options),
            DigitalMultimeterModel.KeithleyDmm7512 => new KeithleyDmm7512Module(options),
            _ => throw new ArgumentOutOfRangeException(nameof(model), "不支持的数字万用表型号。")
        };
    }

    /// <summary>按稳定型号 ID（如 <c>keithley.dmm6500</c>）或型号名称创建单会话数字万用表驱动。</summary>
    /// <param name="modelIdOrName">稳定型号 ID 或型号名称。</param>
    /// <param name="options">通信连接配置。</param>
    public static IDigitalMultimeter Create(string modelIdOrName, InstrumentOption options)
    {
        if (string.IsNullOrWhiteSpace(modelIdOrName))
            throw new ArgumentException("数字万用表型号标识或名称不能为空。", nameof(modelIdOrName));
        ArgumentNullException.ThrowIfNull(options);
        return Create(ParseModel(modelIdOrName), options);
    }

    /// <summary>使用 TCP/LAN 配置快捷创建数字万用表驱动实例（不主动打开连接）。</summary>
    /// <param name="model">目标型号枚举。</param>
    /// <param name="ipAddress">设备或模块 IP 地址。</param>
    /// <param name="port">设备通信端口（Keithley SCPI 默认常见 5025）。</param>
    /// <param name="timeoutMs">默认读写超时，单位 ms，默认 3000。</param>
    public static IDigitalMultimeter CreateTcp(DigitalMultimeterModel model, string ipAddress, int port, int timeoutMs = 3000)
        => Create(model, new LanOption
        {
            IpAddress = ipAddress,
            Port = port,
            Timeout = timeoutMs
        });

    /// <summary>创建管理两个独立 IP 模块的 <see cref="KeithleyDmm7512"/> 机箱宿主。</summary>
    /// <param name="module1Options">模块 1 连接配置。</param>
    /// <param name="module2Options">模块 2 连接配置。</param>
    public static KeithleyDmm7512 CreateDualModuleDmm7512(InstrumentOption module1Options, InstrumentOption module2Options)
        => new(module1Options, module2Options);

    /// <summary>自动连接万用表、发送 <c>*IDN?</c> 识别型号，并返回已完成连接与身份核对的驱动实例。</summary>
    /// <param name="options">连接配置，必须允许新建/重建底层通信通道。</param>
    /// <param name="commandOptions">探测与初始化阶段的超时及取消配置。</param>
    /// <param name="traceHandler">可选的命令收发跟踪回调。</param>
    public static async Task<IDigitalMultimeter> ConnectAndDetectAsync(
        InstrumentOption options,
        CommandOptions? commandOptions = null,
        Action<InstrumentTraceEvent>? traceHandler = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.CanRecreateCommunication)
            throw new ArgumentException("当前通信配置不允许重复创建连接，请直接使用 Create(model, options) 创建对应型号驱动。", nameof(options));

        DigitalMultimeterModel detectedModel;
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

    private static DigitalMultimeterModel ParseIdentityModel(string identity)
    {
        var fields = identity.Split(',');
        var modelField = fields.Length >= 2 ? fields[1].Trim() : identity;
        var text = modelField.ToUpperInvariant();
        if (text.Contains("DMM6500", StringComparison.Ordinal)) return DigitalMultimeterModel.KeithleyDmm6500;
        if (text.Contains("DMM7512", StringComparison.Ordinal)) return DigitalMultimeterModel.KeithleyDmm7512;
        throw new NotSupportedException($"无法从设备身份识别数字万用表型号：{identity}");
    }

    private static DigitalMultimeterModel ParseModel(string modelIdOrName)
    {
        var normalized = modelIdOrName.Trim().ToUpperInvariant();
        return normalized switch
        {
            "KEITHLEY.DMM6500" or "KEITHLEY DMM6500" or "DMM6500" => DigitalMultimeterModel.KeithleyDmm6500,
            "KEITHLEY.DMM7512" or "KEITHLEY DMM7512" or "DMM7512" => DigitalMultimeterModel.KeithleyDmm7512,
            _ => throw new NotSupportedException($"未识别或暂不支持的数字万用表型号：{modelIdOrName}。")
        };
    }

    private sealed class IdentityProbeInstrument(InstrumentOption options) : InstrumentBase(options);
}
