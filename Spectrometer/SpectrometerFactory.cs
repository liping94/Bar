using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Spectrometer.Enums;
using Spectrometer.Implements;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace Spectrometer;

/// <summary>提供光谱仪能力查询、按型号创建以及自动探测创建的统一入口。</summary>
public static class SpectrometerFactory
{
    /// <summary>当前类库内置支持的所有光谱仪型号能力列表。</summary>
    public static IReadOnlyList<SpectrometerCapabilities> SupportedModels { get; } = Array.AsReadOnly([
        Aq6370.ModelCapabilities,
        Cy6362D.ModelCapabilities,
        Ae8600.ModelCapabilities,
        Ms9740.ModelCapabilities
    ]);

    /// <summary>查询指定型号枚举的能力描述。</summary>
    /// <param name="model">光谱仪系列型号。</param>
    public static SpectrometerCapabilities GetCapabilities(SpectrometerModel model) => model switch
    {
        SpectrometerModel.Aq6370 => Aq6370.ModelCapabilities,
        SpectrometerModel.Cy6362D => Cy6362D.ModelCapabilities,
        SpectrometerModel.Ae8600 => Ae8600.ModelCapabilities,
        SpectrometerModel.Ms9740 => Ms9740.ModelCapabilities,
        _ => throw new ArgumentOutOfRangeException(nameof(model), "不支持的光谱仪型号。")
    };

    /// <summary>按指定型号与通信配置创建未打开连接的光谱仪驱动实例。</summary>
    /// <param name="model">目标光谱仪系列型号。</param>
    /// <param name="options">通信连接配置（如 <see cref="LanOption"/>、VISA 配置或 <see cref="CustomCommunicationOption"/>）。</param>
    public static ISpectrometer Create(SpectrometerModel model, InstrumentOption options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return model switch
        {
            SpectrometerModel.Aq6370 => new Aq6370(options),
            SpectrometerModel.Cy6362D => new Cy6362D(options),
            SpectrometerModel.Ae8600 => new Ae8600(options),
            SpectrometerModel.Ms9740 => new Ms9740(options),
            _ => throw new ArgumentOutOfRangeException(nameof(model), "不支持的光谱仪型号。")
        };
    }

    /// <summary>按稳定型号 ID（如 <c>spectrometer.aq6370</c>）或具体型号名称（如 <c>AQ6370D</c>、<c>MS9740A</c>）创建驱动实例。</summary>
    /// <param name="modelIdOrName">稳定型号 ID 或设备型号名称。</param>
    /// <param name="options">通信连接配置。</param>
    public static ISpectrometer Create(string modelIdOrName, InstrumentOption options)
    {
        if (string.IsNullOrWhiteSpace(modelIdOrName))
            throw new ArgumentException("光谱仪型号标识或名称不能为空。", nameof(modelIdOrName));
        ArgumentNullException.ThrowIfNull(options);
        return Create(ParseModel(modelIdOrName), options);
    }

    /// <summary>使用 TCP/LAN 配置快捷创建光谱仪驱动实例（不主动打开连接）。</summary>
    /// <param name="model">目标光谱仪系列型号。</param>
    /// <param name="ipAddress">设备 IP 地址或主机名。</param>
    /// <param name="port">设备远程控制端口。</param>
    /// <param name="timeoutMs">通信超时时间，单位 ms，默认 3000。</param>
    public static ISpectrometer CreateTcp(SpectrometerModel model, string ipAddress, int port, int timeoutMs = 3000)
        => Create(model, new LanOption
        {
            IpAddress = ipAddress,
            Port = port,
            Timeout = timeoutMs
        });

    /// <summary>自动连接设备、查询 <c>*IDN?</c> 识别型号，并返回已完成连接与协议初始化的驱动实例。</summary>
    /// <param name="options">连接配置，必须允许新建/重建底层通信通道。</param>
    /// <param name="commandOptions">探测与初始化阶段的超时及取消配置。</param>
    /// <param name="traceHandler">可选的命令收发跟踪回调（同时覆盖探测阶段和正式驱动阶段）。</param>
    public static async Task<ISpectrometer> ConnectAndDetectAsync(
        InstrumentOption options,
        CommandOptions? commandOptions = null,
        Action<InstrumentTraceEvent>? traceHandler = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.CanRecreateCommunication)
            throw new ArgumentException("当前通信配置不允许重复创建连接，请直接使用 Create(model, options) 创建对应型号驱动。", nameof(options));

        SpectrometerModel detectedModel;
        using (var probe = new IdentityProbeInstrument(options))
        {
            probe.TraceHandler = traceHandler;
            var cancellation = commandOptions?.CancellationToken ?? default;
            await Task.Run(probe.Open, cancellation).ConfigureAwait(false);
            var identity = await Task.Run(() => probe.ProbeIdentity(commandOptions), cancellation).ConfigureAwait(false);
            var fields = identity.Split(',');
            var modelField = fields.Length >= 2 ? fields[1].Trim() : identity;
            detectedModel = ParseModel(modelField);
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

    private static SpectrometerModel ParseModel(string modelIdOrName)
    {
        var normalized = modelIdOrName.Trim().ToUpperInvariant();
        return normalized switch
        {
            "SPECTROMETER.AQ6370" or "AQ6360" or "AQ6370" or "AQ6370B" or "AQ6370C" or "AQ6370D" or "AQ6370E"
                => SpectrometerModel.Aq6370,
            "SPECTROMETER.CY6362D" or "CY6362D"
                => SpectrometerModel.Cy6362D,
            "SPECTROMETER.AE8600" or "AE8X" or "AE8500" or "AE8600"
                => SpectrometerModel.Ae8600,
            "SPECTROMETER.MS9740" or "MS9740" or "MS9740A" or "MS9740B"
                => SpectrometerModel.Ms9740,
            _ => throw new NotSupportedException($"未识别或暂不支持的光谱仪型号：{modelIdOrName}。")
        };
    }

    private sealed class IdentityProbeInstrument : InstrumentBase
    {
        private readonly InstrumentConnectionMode _mode;

        public IdentityProbeInstrument(InstrumentOption options) : base(options)
            => _mode = options.ConnectionMode;

        protected override string CommandTerminator => _mode == InstrumentConnectionMode.Tcp ? "\r\n" : base.CommandTerminator;

        public string ProbeIdentity(CommandOptions? options)
            => Transaction(() =>
            {
                if (_mode == InstrumentConnectionMode.Tcp)
                {
                    const string command = "open \"anonymous\"";
                    var response = Query(command).Trim().TrimEnd('.');
                    if (!response.Equals("READY", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!response.Equals("AUTHENTICATE CRAM-MD5", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"光谱仪 TCP 匿名握手失败，响应为 {response}。");
                        response = Query(command).Trim().TrimEnd('.');
                        if (!response.Equals("READY", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"光谱仪未接受匿名口令，响应为 {response}。");
                    }
                }
                return Query("*IDN?").Trim();
            }, options);
    }
}
