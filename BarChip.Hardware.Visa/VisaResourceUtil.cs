namespace BarChip.Hardware.Visa;

/// <summary>生成常用接口的标准 VISA 资源描述符。</summary>
public static class VisaResourceUtil
{
    /// <summary>生成 GPIB 资源描述符。</summary>
    /// <param name="address">设备 GPIB 地址（0–30）。</param>
    /// <param name="board">接口板编号，默认 0。</param>
    /// <returns>VISA GPIB 资源描述符。</returns>
    public static string FromGpib(int address, int board = 0)
    {
        if (board < 0) throw new ArgumentOutOfRangeException(nameof(board), "GPIB 接口板编号不能小于 0。");
        if (address is < 0 or > 30) throw new ArgumentOutOfRangeException(nameof(address), "GPIB 设备地址须为 0–30。");
        return $"GPIB{board}::{address}::INSTR";
    }

    /// <summary>生成 LAN / VXI-11 资源描述符。</summary>
    /// <param name="ip">设备 IP 地址。</param>
    /// <param name="board">接口板编号，默认 0。</param>
    /// <param name="instrumentName">逻辑仪器名称，默认 <c>inst0</c>。</param>
    /// <returns>VISA LAN/VXI-11 资源描述符。</returns>
    public static string FromTcpIp(string ip, int board = 0, string instrumentName = "inst0")
    {
        if (board < 0) throw new ArgumentOutOfRangeException(nameof(board), "TCPIP 接口板编号不能小于 0。");
        if (string.IsNullOrWhiteSpace(ip)) throw new ArgumentException("IP 地址不能为空。", nameof(ip));
        var inst = string.IsNullOrWhiteSpace(instrumentName) ? "inst0" : instrumentName.Trim();
        return $"TCPIP{board}::{ip.Trim()}::{inst}::INSTR";
    }

    /// <summary>生成 USB-TMC 资源描述符。</summary>
    /// <param name="vendorId">设备厂商标识（例如 Keithley 为 <c>0x05E6</c>）。</param>
    /// <param name="productId">产品信息标识（例如 <c>0x2601</c>、<c>0x2602</c>）。</param>
    /// <param name="serialNumber">设备序列号。</param>
    /// <param name="board">接口板编号，默认 0。</param>
    /// <returns>VISA USB 资源描述符。</returns>
    public static string FromUsb(string vendorId, string productId, string serialNumber, int board = 0)
    {
        if (board < 0) throw new ArgumentOutOfRangeException(nameof(board), "USB 接口板编号不能小于 0。");
        if (string.IsNullOrWhiteSpace(vendorId)) throw new ArgumentException("USB 厂商标识不能为空。", nameof(vendorId));
        if (string.IsNullOrWhiteSpace(productId)) throw new ArgumentException("USB 产品标识不能为空。", nameof(productId));
        if (string.IsNullOrWhiteSpace(serialNumber)) throw new ArgumentException("USB 设备序列号不能为空。", nameof(serialNumber));
        return $"USB{board}::{vendorId.Trim()}::{productId.Trim()}::{serialNumber.Trim()}::INSTR";
    }

    /// <summary>生成串口 VISA 资源描述符。</summary>
    /// <param name="comIndex">串口编号（从 1 开始）。</param>
    /// <returns>VISA 串口资源描述符。</returns>
    public static string FromComPort(int comIndex)
    {
        if (comIndex < 1) throw new ArgumentOutOfRangeException(nameof(comIndex), "串口编号必须大于或等于 1。");
        return $"ASRL{comIndex}::INSTR";
    }
}
