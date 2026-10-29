using System.ComponentModel;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Models;

public enum HardwareKind { SourceMeter = 0, Spectrometer = 1, MotionController = 2 }
public enum HardwareConnectionMode { Lan, Serial, Gpib, Vxi11 }
public enum HardwareConnectionStatus { Disconnected, Connecting, Connected, Disconnecting, Failed, Reconnecting }

/// <summary>
/// 只保存配置数据；连接会话、页面草稿和运行状态不写入配置文件。
/// </summary>
public class HardwareInfo : HardwareSettings
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id { get; set; } = Guid.NewGuid();
   /// <summary>
   /// 种类。
   /// </summary>
   public HardwareKind Kind { get; set; }
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 型号或编辑模型。
   /// </summary>
   public string Model { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 设备型号标识。
   /// </summary>
   public string ModelId { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// null 表示旧配置尚未配置档位；空集合表示用户明确未启用任何档位。
   /// </summary>
   public Instrument.Models.SourceRangeProfile? SourceRanges { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 设备连接方式。
   /// </summary>
   public HardwareConnectionMode ConnectionMode { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 是否在启动时自动连接。
   /// </summary>
   public bool AutoConnect { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 超时时间。
   /// </summary>
   public string Timeout { get; set => SetProperty(ref field, value); } = "3000";
   /// <summary>
   /// 网络连接配置。
   /// </summary>
   public LanHardwareSettings Lan { get; set; } = new();
   /// <summary>
   /// 串口连接配置。
   /// </summary>
   public SerialHardwareSettings Serial { get; set; } = new();
   /// <summary>
   /// GPIB 连接配置。
   /// </summary>
   public GpibHardwareSettings Gpib { get; set; } = new();
   /// <summary>
   /// VXI 连接配置。
   /// </summary>
   public VxiHardwareSettings Vxi { get; set; } = new();

   /// <summary>
   /// 通信连接。
   /// </summary>
   [JsonIgnore]
   public HardwareSettings Connection => ConnectionMode switch
   {
      HardwareConnectionMode.Serial => Serial,
      HardwareConnectionMode.Gpib => Gpib,
      HardwareConnectionMode.Vxi11 => Vxi,
      _ => Lan
   };

   /// <summary>
   /// 连接端点。
   /// </summary>
   [JsonIgnore]
   public string Endpoint => ConnectionMode switch
   {
      HardwareConnectionMode.Serial => $"{Serial.PortName} · {Serial.BaudRate} bps",
      HardwareConnectionMode.Gpib => $"GPIB{Gpib.Board}::{Gpib.Address}::INSTR",
      HardwareConnectionMode.Vxi11 => $"TCPIP0::{Vxi.IpAddress}::{Vxi.InstrumentName}::INSTR",
      _ => $"{Lan.IpAddress}:{Lan.Port}"
   };

   /// <summary>
   /// 复制当前选中项的数据。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public HardwareInfo Copy() => JsonConvert.DeserializeObject<HardwareInfo>(JsonConvert.SerializeObject(this))!;
   /// <summary>
   /// 生成配置比较使用的稳定内容指纹。
   /// </summary>
   /// <returns>用于比较配置内容是否相同的指纹文本。</returns>
   internal string Fingerprint() => JsonConvert.SerializeObject(this);

   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
   public override string Validate()
   {
      var errors = new[] { this[nameof(Name)], this[nameof(Model)], this[nameof(Timeout)] };
      if (!Enum.IsDefined(typeof(HardwareKind), Kind) || !Enum.IsDefined(typeof(HardwareConnectionMode), ConnectionMode))
         return BarChip.Language.LangService.Instance.GetValue("UiInvalidDeviceOrConnectionType");
      var connectionError = HardwareConnectionRules.Validate(this);
      if (connectionError.Length > 0) return connectionError;
      if (Kind == HardwareKind.SourceMeter)
      {
         var descriptor = Instrument.Metadata.InstrumentModelCatalog.BuiltIn.Find(ModelId);
         if (descriptor is null) return BarChip.Language.LangService.Instance.GetValue("UiSelectAValidSourceMeterModel");
         if (SourceRanges is not null)
         {
            if (descriptor is null || SourceRanges.ModelId != descriptor.Id) return BarChip.Language.LangService.Instance.GetValue("UiRangeSettingsDoNotMatchTheSourceMeterModel");
            var rangeError = SourceRanges.Validate();
            if (rangeError.Length > 0) return rangeError;
         }
      }
      return string.Join(Environment.NewLine, errors.Append(Connection.Validate()).Where(error => !string.IsNullOrEmpty(error)));
   }

   /// <summary>
   /// 获取当前配置的验证错误。
   /// </summary>
   /// <param name="property">属性元数据。</param>
   /// <returns>当前配置的验证错误。</returns>
   protected override string GetError(string property) => property switch
   {
      nameof(Name) when string.IsNullOrWhiteSpace(Name) => BarChip.Language.LangService.Instance.GetValue("UiEnterADeviceName"),
      nameof(Model) when string.IsNullOrWhiteSpace(Model) => BarChip.Language.LangService.Instance.GetValue("UiEnterADeviceModel"),
      nameof(Timeout) when !InRange(Timeout, 1, 600000) => BarChip.Language.LangService.Instance.GetValue("UiCommunicationTimeoutMustBe1600000Ms"),
      nameof(ConnectionMode) => HardwareConnectionRules.Validate(this),
      _ => ""
   };
}

/// <summary>
/// 通信参数的数据模板直接绑定此类；只校验当前连接方式。
/// </summary>
public abstract class HardwareSettings : BindableBase, IDataErrorInfo
{
   /// <summary>
   /// 错误信息。
   /// </summary>
   [JsonIgnore] public string Error => Validate();
   [JsonIgnore] public string this[string columnName] => GetError(columnName);
   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
   public abstract string Validate();
   /// <summary>
   /// 获取当前配置的验证错误。
   /// </summary>
   /// <param name="property">属性元数据。</param>
   /// <returns>当前配置的验证错误。</returns>
   protected abstract string GetError(string property);
   /// <summary>
   /// 判断数值是否处于允许范围内。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="min">下限值。</param>
   /// <param name="max">上限值。</param>
   /// <returns>数值是否处于允许范围内。</returns>
   protected static bool InRange(string? value, int min, int max) =>
      int.TryParse(value, out var number) && number >= min && number <= max;
   /// <summary>
   /// 判断字符串是否为有效的 IP 地址。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <returns>字符串是否为有效的 IP 地址的判断结果。</returns>
   protected static bool IsIp(string? value) =>
      IPAddress.TryParse(value, out var address) && address.AddressFamily == AddressFamily.InterNetwork
      && value?.Split('.').Length == 4;
}

public class LanHardwareSettings : HardwareSettings
{
   /// <summary>
   /// 设备 IP 地址。
   /// </summary>
   public string IpAddress { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 通信端口。
   /// </summary>
   public string Port { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { this[nameof(IpAddress)], this[nameof(Port)] }.Where(error => error.Length > 0));
   /// <summary>
   /// 获取当前配置的验证错误。
   /// </summary>
   /// <param name="property">属性元数据。</param>
   /// <returns>当前配置的验证错误。</returns>
   protected override string GetError(string property) => property switch
   {
      nameof(IpAddress) when !IsIp(IpAddress) => BarChip.Language.LangService.Instance.GetValue("UiEnterAValidIPv4Address"),
      nameof(Port) when !InRange(Port, 1, 65535) => BarChip.Language.LangService.Instance.GetValue("UiPortMustBeBetween1And65535"),
      _ => ""
   };
}

public class SerialHardwareSettings : HardwareSettings
{
   /// <summary>
   /// 通信端口名称。
   /// </summary>
   public string PortName { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 串口波特率。
   /// </summary>
   public int BaudRate { get; set => SetProperty(ref field, value); } = 9600;
   /// <summary>
   /// 串口数据位数。
   /// </summary>
   public int DataBits { get; set => SetProperty(ref field, value); } = 8;
   /// <summary>
   /// 串口校验方式。
   /// </summary>
   public Parity Parity { get; set => SetProperty(ref field, value); } = Parity.None;
   /// <summary>
   /// 串口停止位。
   /// </summary>
   public StopBits StopBits { get; set => SetProperty(ref field, value); } = StopBits.One;
   /// <summary>
   /// 流程控制设置。
   /// </summary>
   public Handshake Handshake { get; set => SetProperty(ref field, value); } = Handshake.None;
   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { nameof(PortName), nameof(BaudRate), nameof(DataBits), nameof(Parity), nameof(StopBits), nameof(Handshake) }
         .Select(GetError).Where(error => error.Length > 0));
   /// <summary>
   /// 获取当前配置的验证错误。
   /// </summary>
   /// <param name="property">属性元数据。</param>
   /// <returns>当前配置的验证错误。</returns>
   protected override string GetError(string property) => property switch
   {
      nameof(PortName) when !System.Text.RegularExpressions.Regex.IsMatch(PortName?.Trim() ?? "", @"\ACOM[1-9][0-9]*\z",
         System.Text.RegularExpressions.RegexOptions.IgnoreCase) => BarChip.Language.LangService.Instance.GetValue("UiEnterAValidSerialPortEGCOM3"),
      nameof(BaudRate) when BaudRate <= 0 => BarChip.Language.LangService.Instance.GetValue("UiBaudRateMustBeGreaterThan0"),
      nameof(DataBits) when DataBits is < 5 or > 8 => BarChip.Language.LangService.Instance.GetValue("UiDataBitsMustBeBetween5And8"),
      nameof(Parity) when !Enum.IsDefined(typeof(Parity), Parity) => BarChip.Language.LangService.Instance.GetValue("UiSelectValidParity"),
      nameof(StopBits) when !Enum.IsDefined(typeof(StopBits), StopBits) || StopBits == StopBits.None => BarChip.Language.LangService.Instance.GetValue("UiSelectValidStopBits"),
      nameof(Handshake) when !Enum.IsDefined(typeof(Handshake), Handshake) => BarChip.Language.LangService.Instance.GetValue("UiSelectValidFlowControl"),
      _ => ""
   };
}

public class GpibHardwareSettings : HardwareSettings
{
   /// <summary>
   /// 接口板编号。
   /// </summary>
   public string Board { get; set => SetProperty(ref field, value); } = "0";
   /// <summary>
   /// 设备地址。
   /// </summary>
   public string Address { get; set => SetProperty(ref field, value); } = "1";
   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { this[nameof(Board)], this[nameof(Address)] }.Where(error => error.Length > 0));
   /// <summary>
   /// 获取当前配置的验证错误。
   /// </summary>
   /// <param name="property">属性元数据。</param>
   /// <returns>当前配置的验证错误。</returns>
   protected override string GetError(string property) => property switch
   {
      nameof(Board) when !InRange(Board, 0, 255) => BarChip.Language.LangService.Instance.GetValue("UiGPIBControllerMustBeBetween0And255"),
      nameof(Address) when !InRange(Address, 0, 30) => BarChip.Language.LangService.Instance.GetValue("UiGPIBDeviceAddressMustBeBetween0And30"),
      _ => ""
   };
}

public class VxiHardwareSettings : HardwareSettings
{
   /// <summary>
   /// 设备 IP 地址。
   /// </summary>
   public string IpAddress { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 仪器名称。
   /// </summary>
   public string InstrumentName { get; set => SetProperty(ref field, value); } = "inst0";
   /// <summary>
   /// 检查配置的内容和引用是否有效。
   /// </summary>
   /// <returns>首个无效配置的说明；通过验证时为空文本。</returns>
   public override string Validate() => string.Join(Environment.NewLine,
      new[] { this[nameof(IpAddress)], this[nameof(InstrumentName)] }.Where(error => error.Length > 0));
   /// <summary>
   /// 获取当前配置的验证错误。
   /// </summary>
   /// <param name="property">属性元数据。</param>
   /// <returns>当前配置的验证错误。</returns>
   protected override string GetError(string property) => property switch
   {
      nameof(IpAddress) when !IsIp(IpAddress) => BarChip.Language.LangService.Instance.GetValue("UiEnterAValidIPv4Address"),
      nameof(InstrumentName) when string.IsNullOrWhiteSpace(InstrumentName) || InstrumentName.Contains("::")
         => BarChip.Language.LangService.Instance.GetValue("UiEnterAValidInstrumentNameEGInst0"),
      _ => ""
   };
}

/// <summary>
/// 硬件配置下拉项。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Title">标题。</param>
public sealed record HardwareChoice<T>(T Value, string Title);

public static class HardwareLabels
{
   /// <summary>
   /// 取得硬件类型的显示名称。
   /// </summary>
   /// <param name="kind">种类。</param>
   /// <returns>硬件类型的显示名称。</returns>
   public static string Title(this HardwareKind kind) => kind switch
   {
      HardwareKind.SourceMeter => BarChip.Language.LangService.Instance.GetValue("UiSourceMeter"),
      HardwareKind.Spectrometer => BarChip.Language.LangService.Instance.GetValue("UiSpectrometer"),
      HardwareKind.MotionController => BarChip.Language.LangService.Instance.GetValue("UiMotionControl"),
      _ => BarChip.Language.LangService.Instance.GetValue("UiUnknownDevice")
   };
}
