namespace Instrument.Utils;

public class VisaResourceUtil
{
   /// <summary>
   /// Gpib描述符
   /// </summary>
   /// <param name="address">设备地址。</param>
   /// <param name="board">接口板编号。</param>
   /// <returns>VISA GPIB 资源描述符。</returns>
   public static string FromGpib(int address,int board = 0) => $"GPIB{board}::{address}::INSTR";

   /// <summary>
   /// LAN/VXI-11描述符
   /// </summary>
   /// <param name="ip">设备 IP 地址。</param>
   /// <param name="board">接口板编号。</param>
   /// <returns>VISA LAN/VXI-11 资源描述符。</returns>
   public static string FromTcpIp(string ip, int board = 0) => $"TCPIP{board}::{ip}::inst0::INSTR";

   /// <summary>
   /// USE-TCM描述符
   /// </summary>
   /// <param name="vendorId">设备厂商标识。</param>
   /// <param name="productId">产品信息标识。</param>
   /// <param name="serialNumber">设备序列号。</param>
   /// <param name="board">接口板编号。</param>
   /// <returns>VISA USB 资源描述符。</returns>
   public static string FromUsb(string vendorId, string productId, string serialNumber, int board = 0) => $"USB{board}::{vendorId}::{productId}::{serialNumber}::INSTR";

   /// <summary>
   /// 串口描述符
   /// </summary>
   /// <param name="comIndex">串口编号。</param>
   /// <returns>VISA 串口资源描述符。</returns>
   public static string FromComPort(int comIndex) => $"ASRL{comIndex}::INSTR";

}