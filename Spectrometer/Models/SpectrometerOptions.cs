using Spectrometer.Enums;

namespace Spectrometer.Models;

public class SpectrometerOptions
{
   /// <summary>
   /// 连接方式
   /// </summary>
   public ConnectMode ConnectMode { get; set; } = ConnectMode.Lan;
   /// <summary>
   /// 设备型号
   /// </summary>
   public string? DeviceModel { get; set; }

   /// <summary>
   /// 网络连接配置 vxi-ii连接也属于网络的一种
   /// </summary>
   public LanInfo? LanInfo { get; set; } = new();

   /// <summary>
   /// GPIB连接配置
   /// </summary>

   public GpibInfo? Gpib { get; set; } = new();
}

public class LanInfo
{
   /// <summary>
   /// ip地址
   /// </summary>
   public string? Ip { get; set; }

   /// <summary>
   /// 端口号
   /// </summary>
   public string? Port { get; set; }
}

public class GpibInfo
{
   /// <summary>
   /// 名称
   /// </summary>
   public string? Name { get; set; }

   /// <summary>
   /// 通道
   /// </summary>
   public string? Channel { get; set; }
}