namespace Instrument.Interfaces;

/// <summary>
/// 仪表通信方式。
/// </summary>
public enum CommunicationType
{
    /// <summary>
    /// 使用 TCP 连接。
    /// </summary>
    Tcp,

    /// <summary>
    /// 使用 VISA 连接。
    /// </summary>
    Visa
}

/// <summary>
/// 所有仪表共用的通信配置。
/// </summary>
public sealed class InstrumentOptions
{
    /// <summary>
    /// 获取或设置通信方式。
    /// </summary>
    public CommunicationType CommunicationType { get; init; }

    /// <summary>
    /// 获取或设置 TCP 仪表的 IP 地址。
    /// </summary>
    public string? IpAddress { get; init; }

    /// <summary>
    /// 获取或设置 TCP 端口。
    /// 使用 TCP 通信时必须显式设置。
    /// </summary>
    public int? Port { get; init; }

    /// <summary>
    /// 获取或设置完整的 VISA 资源名称。
    /// </summary>
    public string? VisaResourceName { get; init; }

    /// <summary>
    /// 获取或设置通信超时时间，单位 ms。
    /// </summary>
    public int Timeout { get; init; } = 3000;
}
