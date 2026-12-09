namespace BarChip.Hardware.Core.Interfaces;

/// <summary>
/// 仪器支持的接口或协议，由具体连接配置提供，用于型号能力校验。
/// </summary>
public enum InstrumentConnectionMode
{
    /// <summary>TCP Socket 文本连接。</summary>
    Tcp,
    /// <summary>COM 串口，可通过 SerialPort 或 VISA ASRL 访问。</summary>
    Serial,
    /// <summary>GPIB 总线连接。</summary>
    Gpib,
    /// <summary>通过 VISA TCPIP INSTR 资源访问的网络仪器。</summary>
    Vxi11,
    /// <summary>通过 VISA USB-TMC (USB488) 访问的 USB 仪表。</summary>
    UsbTmc
}
