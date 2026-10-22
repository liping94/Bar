using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Models;

public enum HardwareKind { SourceMeter = 0, Spectrometer = 1, MotionController = 2 }
public enum HardwareConnectionMode { Lan, Serial, Gpib, Vxi11 }
public enum HardwareConnectionStatus { Disconnected, Connecting, Connected, Disconnecting, Failed, Reconnecting }

/// <summary>只保存配置数据；连接会话、页面草稿和运行状态不写入配置文件。</summary>
public class HardwareInfo : HardwareSettings
{
   public Guid Id { get; set; } = Guid.NewGuid();
   public HardwareKind Kind { get; set; }
   public string Name { get; set => SetProperty(ref field, value); } = "";
   public string Model { get; set => SetProperty(ref field, value); } = "";
   public HardwareConnectionMode ConnectionMode { get; set => SetProperty(ref field, value); }
   public bool AutoConnect { get; set => SetProperty(ref field, value); }
   public string Timeout { get; set => SetProperty(ref field, value); } = "3000";
   public LanHardwareSettings Lan { get; set; } = new();
   public SerialHardwareSettings Serial { get; set; } = new();
   public GpibHardwareSettings Gpib { get; set; } = new();
   public VxiHardwareSettings Vxi { get; set; } = new();

   [JsonIgnore]
   public HardwareSettings Connection => ConnectionMode switch
   {
      HardwareConnectionMode.Serial => Serial,
      HardwareConnectionMode.Gpib => Gpib,
      HardwareConnectionMode.Vxi11 => Vxi,
      _ => Lan
   };

   [JsonIgnore]
   public string Endpoint => ConnectionMode switch
   {
      HardwareConnectionMode.Serial => $"{Serial.PortName} · {Serial.BaudRate} bps",
      HardwareConnectionMode.Gpib => $"GPIB{Gpib.Board}::{Gpib.Address}::INSTR",
      HardwareConnectionMode.Vxi11 => $"TCPIP0::{Vxi.IpAddress}::{Vxi.InstrumentName}::INSTR",
      _ => $"{Lan.IpAddress}:{Lan.Port}"
   };

   public HardwareInfo Copy() => JsonConvert.DeserializeObject<HardwareInfo>(JsonConvert.SerializeObject(this))!;
   internal string Fingerprint() => JsonConvert.SerializeObject(this);

   public override string Validate()
   {
      var errors = new[] { this[nameof(Name)], this[nameof(Model)], this[nameof(Timeout)] };
      if (!Enum.IsDefined(typeof(HardwareKind), Kind) || !Enum.IsDefined(typeof(HardwareConnectionMode), ConnectionMode))
         return "设备类型或连接方式无效。";
      if (Kind == HardwareKind.SourceMeter && ConnectionMode is not (HardwareConnectionMode.Lan or HardwareConnectionMode.Serial)
          || Kind == HardwareKind.Spectrometer && ConnectionMode == HardwareConnectionMode.Serial
          || Kind == HardwareKind.MotionController && ConnectionMode != HardwareConnectionMode.Lan)
         return "当前设备类型不支持此连接方式。";
      return string.Join(Environment.NewLine, errors.Append(Connection.Validate()).Where(error => !string.IsNullOrEmpty(error)));
   }

   protected override string GetError(string property) => property switch
   {
      nameof(Name) when string.IsNullOrWhiteSpace(Name) => "请输入设备名称。",
      nameof(Model) when string.IsNullOrWhiteSpace(Model) => "请输入设备型号。",
      nameof(Timeout) when !InRange(Timeout, 1, 600000) => "通信超时须为 1–600000 ms。",
      _ => ""
   };
}

/// <summary>通信参数的数据模板直接绑定此类；只校验当前连接方式。</summary>
public abstract class HardwareSettings : BindableBase, IDataErrorInfo
{
   [JsonIgnore] public string Error => Validate();
   [JsonIgnore] public string this[string columnName] => GetError(columnName);
   public abstract string Validate();
   protected abstract string GetError(string property);
   protected static bool InRange(string? value, int min, int max) =>
      int.TryParse(value, out var number) && number >= min && number <= max;
   protected static bool IsIp(string? value) =>
      IPAddress.TryParse(value, out var address) && address.AddressFamily == AddressFamily.InterNetwork
      && value?.Split('.').Length == 4;
}

public class LanHardwareSettings : HardwareSettings
{
   public string IpAddress { get; set => SetProperty(ref field, value); } = "";
   public string Port { get; set => SetProperty(ref field, value); } = "";
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { this[nameof(IpAddress)], this[nameof(Port)] }.Where(error => error.Length > 0));
   protected override string GetError(string property) => property switch
   {
      nameof(IpAddress) when !IsIp(IpAddress) => "请输入有效的 IPv4 地址。",
      nameof(Port) when !InRange(Port, 1, 65535) => "端口须为 1–65535。",
      _ => ""
   };
}

public class SerialHardwareSettings : HardwareSettings
{
   public string PortName { get; set => SetProperty(ref field, value); } = "";
   public int BaudRate { get; set => SetProperty(ref field, value); } = 9600;
   public short DataBits { get; set => SetProperty(ref field, value); } = 8;
   public string Parity { get; set => SetProperty(ref field, value); } = "None";
   public string StopBits { get; set => SetProperty(ref field, value); } = "One";
   public string FlowControl { get; set => SetProperty(ref field, value); } = "None";
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { nameof(PortName), nameof(BaudRate), nameof(DataBits), nameof(Parity), nameof(StopBits), nameof(FlowControl) }
         .Select(GetError).Where(error => error.Length > 0));
   protected override string GetError(string property) => property switch
   {
      nameof(PortName) when !System.Text.RegularExpressions.Regex.IsMatch(PortName ?? "", @"^COM[1-9]\d*$",
         System.Text.RegularExpressions.RegexOptions.IgnoreCase) => "请输入有效串口，例如 COM3。",
      nameof(BaudRate) when BaudRate <= 0 => "波特率必须大于 0。",
      nameof(DataBits) when DataBits is < 5 or > 8 => "数据位须为 5–8。",
      nameof(Parity) when Parity is not ("None" or "Odd" or "Even") => "请选择有效的校验位。",
      nameof(StopBits) when StopBits is not ("One" or "Two") => "请选择有效的停止位。",
      nameof(FlowControl) when FlowControl is not ("None" or "RtsCts" or "XOnXOff") => "请选择有效的流控方式。",
      _ => ""
   };
}

public class GpibHardwareSettings : HardwareSettings
{
   public string Board { get; set => SetProperty(ref field, value); } = "0";
   public string Address { get; set => SetProperty(ref field, value); } = "1";
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { this[nameof(Board)], this[nameof(Address)] }.Where(error => error.Length > 0));
   protected override string GetError(string property) => property switch
   {
      nameof(Board) when !InRange(Board, 0, 255) => "GPIB 控制器编号须为 0–255。",
      nameof(Address) when !InRange(Address, 0, 30) => "GPIB 设备地址须为 0–30。",
      _ => ""
   };
}

public class VxiHardwareSettings : HardwareSettings
{
   public string IpAddress { get; set => SetProperty(ref field, value); } = "";
   public string InstrumentName { get; set => SetProperty(ref field, value); } = "inst0";
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { this[nameof(IpAddress)], this[nameof(InstrumentName)] }.Where(error => error.Length > 0));
   protected override string GetError(string property) => property switch
   {
      nameof(IpAddress) when !IsIp(IpAddress) => "请输入有效的 IPv4 地址。",
      nameof(InstrumentName) when string.IsNullOrWhiteSpace(InstrumentName) || InstrumentName.Contains("::")
         => "请输入有效的仪器名称，例如 inst0。",
      _ => ""
   };
}

public sealed record HardwareChoice<T>(T Value, string Title);

public static class HardwareLabels
{
   public static string Title(this HardwareKind kind) => kind switch
   {
      HardwareKind.SourceMeter => "源表",
      HardwareKind.Spectrometer => "光谱仪",
      HardwareKind.MotionController => "运动控制",
      _ => "未知设备"
   };
}
