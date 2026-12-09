using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace BarChip.Hardware.Visa;

/// <summary>VISA 资源连接配置（支持 GPIB、VXI-11、USB-TMC 等资源描述符）。COM 直连请使用 <see cref="SerialOption"/>。</summary>
public sealed class VisaOption : InstrumentOption
{
    /// <summary>完整 VISA 资源名，例如 <c>GPIB0::1::INSTR</c>、<c>TCPIP0::192.168.1.10::inst0::INSTR</c> 或 <c>USB0::0x05E6::0x2601::1234567::INSTR</c>。</summary>
    public string ResourceName { get; init; } = "";

    /// <inheritdoc />
    public override InstrumentConnectionMode ConnectionMode => InstrumentConnectionCapabilities.GetVisaConnectionMode(ResourceName);

    /// <inheritdoc />
    protected override ICommunication CreateCommunication() => new VisaCommunication(this);

    /// <summary>创建 GPIB 连接配置。</summary>
    /// <param name="address">设备 GPIB 地址。</param>
    /// <param name="board">GPIB 接口卡号，默认 0。</param>
    /// <param name="timeoutMs">读写超时时间，单位 ms，默认 3000。</param>
    public static VisaOption FromGpib(int address, int board = 0, int timeoutMs = 3000)
        => new()
        {
            ResourceName = VisaResourceUtil.FromGpib(address, board),
            Timeout = timeoutMs
        };

    /// <summary>创建 VXI-11 网口 VISA 连接配置。</summary>
    /// <param name="ipAddress">设备 IP 地址或主机名。</param>
    /// <param name="instrumentName">VISA 逻辑仪器名称，默认 <c>inst0</c>。</param>
    /// <param name="board">TCPIP 接口编号，默认 0。</param>
    /// <param name="timeoutMs">读写超时时间，单位 ms，默认 3000。</param>
    public static VisaOption FromVxi11(string ipAddress, string instrumentName = "inst0", int board = 0, int timeoutMs = 3000)
        => new()
        {
            ResourceName = VisaResourceUtil.FromTcpIp(ipAddress, board, instrumentName),
            Timeout = timeoutMs
        };

    /// <summary>创建 USB-TMC (USB488) VISA 连接配置。</summary>
    /// <param name="vendorId">设备厂商标识（例如 Keithley 为 <c>0x05E6</c>）。</param>
    /// <param name="productId">产品信息标识（例如 <c>0x2601</c>）。</param>
    /// <param name="serialNumber">设备序列号。</param>
    /// <param name="board">USB 接口卡号，默认 0。</param>
    /// <param name="timeoutMs">读写超时时间，单位 ms，默认 3000。</param>
    public static VisaOption FromUsb(string vendorId, string productId, string serialNumber, int board = 0, int timeoutMs = 3000)
        => new()
        {
            ResourceName = VisaResourceUtil.FromUsb(vendorId, productId, serialNumber, board),
            Timeout = timeoutMs
        };

    /// <summary>直接使用完整的 VISA 资源描述符创建连接配置。</summary>
    /// <param name="resourceName">完整 VISA 资源名称。</param>
    /// <param name="timeoutMs">读写超时时间，单位 ms，默认 3000。</param>
    public static VisaOption FromResource(string resourceName, int timeoutMs = 3000)
        => new()
        {
            ResourceName = resourceName,
            Timeout = timeoutMs
        };
}
