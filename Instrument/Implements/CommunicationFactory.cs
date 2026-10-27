using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// 根据通用仪表配置创建通信对象。
/// </summary>
internal static class CommunicationFactory
{
    /// <summary>
    /// 根据输入配置创建实例。
    /// </summary>
    /// <param name="options">配置选项。</param>
    /// <returns>仪器使用的通信连接。</returns>
    public static ICommunication Create(InstrumentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Timeout <= 0)
            throw new ArgumentOutOfRangeException(nameof(options.Timeout), "通信超时时间必须大于 0");

        return options.CommunicationType switch
        {
            CommunicationType.Tcp => CreateTcp(options),
            CommunicationType.Visa => CreateVisa(options),
            _ => throw new ArgumentOutOfRangeException(
                nameof(options.CommunicationType),
                options.CommunicationType,
                "不支持的通信方式")
        };
    }

    /// <summary>
    /// 创建 TCP 仪器通信连接。
    /// </summary>
    /// <param name="options">配置选项。</param>
    /// <returns>仪器使用的通信连接。</returns>
    private static ICommunication CreateTcp(InstrumentOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.IpAddress))
            throw new ArgumentException("TCP 通信必须配置 IP 地址", nameof(options.IpAddress));
        if (options.Port is not { } port)
            throw new ArgumentException("TCP 通信必须配置端口", nameof(options.Port));
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(options.Port), "TCP 端口必须在 1 到 65535 之间");

        return new TcpCommunication(options.IpAddress, port, options.Timeout);
    }

    /// <summary>
    /// 创建 VISA 仪器通信连接。
    /// </summary>
    /// <param name="options">配置选项。</param>
    /// <returns>仪器使用的通信连接。</returns>
    private static ICommunication CreateVisa(InstrumentOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.VisaResourceName))
            throw new ArgumentException("VISA 通信必须配置资源名称", nameof(options.VisaResourceName));

        return new VisaCommunication(options.VisaResourceName, options.Timeout);
    }
}
