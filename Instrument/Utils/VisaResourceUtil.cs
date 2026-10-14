namespace Instrument.Utils;

public class VisaResourceUtil
{
   /// <summary>
   /// Gpib描述符
   /// </summary>
   /// <param name="address"></param>
   /// <param name="board"></param>
   /// <returns></returns>
   public static string FromGpib(int address,int board = 0) => $"GPIB{board}::{address}::INSTR";

   /// <summary>
   /// LAN/VXI-11描述符
   /// </summary>
   /// <param name="ip"></param>
   /// <param name="board"></param>
   /// <returns></returns>
   public static string FromTcpIp(string ip, int board = 0) => $"TCPIP{board}::{ip}::inst0::INSTR";

   /// <summary>
   /// USE-TCM描述符
   /// </summary>
   /// <param name="vendorId"></param>
   /// <param name="productId"></param>
   /// <param name="serialNumber"></param>
   /// <param name="board"></param>
   /// <returns></returns>
   public static string FromUsb(string vendorId, string productId, string serialNumber, int board = 0) => $"USB{board}::{vendorId}::{productId}::{serialNumber}::INSTR";

   /// <summary>
   /// 串口描述符
   /// </summary>
   /// <param name="comIndex"></param>
   /// <returns></returns>
   public static string FromComPort(int comIndex) => $"ASRL{comIndex}::INSTR";

}