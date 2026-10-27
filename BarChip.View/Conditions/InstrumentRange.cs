using Newtonsoft.Json;

namespace BarChip.View.Conditions;

/// <summary>
/// 带单位的仪表档位；不可变值对象，选择档位时整体替换。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Unit">数值单位。</param>
public sealed record InstrumentRange(
   [property: JsonProperty("value")] double Value,
   [property: JsonProperty("unit")] string Unit)
{
   /// <summary>
   /// 档位的稳定标识。
   /// </summary>
   public string? RangeId { get; init; }
   /// <summary>
   /// 设备型号标识。
   /// </summary>
   public string? ModelId { get; init; }
   /// <summary>
   /// 型号能力定义版本。
   /// </summary>
   public string? CapabilityVersion { get; init; }
   /// <summary>
   /// 工位设备绑定键。
   /// </summary>
   public string DeviceKey { get; init; } = "smu1";
   /// <summary>
   /// 以十进制文本保存的精确数值。
   /// </summary>
   public decimal? ExactValue { get; init; }
   /// <summary>
   /// 解析后的十进制数值。
   /// </summary>
   [JsonIgnore] public decimal DecimalValue => ExactValue ?? checked((decimal)Value);
   /// <summary>
   /// 转换为设备请求。
   /// </summary>
   /// <param name="role">角色信息。</param>
   /// <returns>用于运行时验证和驱动解析的档位请求。</returns>
   public Instrument.Models.SourceRangeRequest ToRequest(Instrument.Models.SourceRangeRole role)
      => new(role, ModelId ?? "", RangeId ?? "", CapabilityVersion ?? "", DecimalValue, Instrument.Units.UnitCatalog.Parse(Unit).Code);
   /// <summary>
   /// 界面显示文本。
   /// </summary>
   [JsonIgnore] public string DisplayText
   {
      get { try { return Instrument.Units.UnitCatalog.Format(DecimalValue, Unit); } catch { return $"{Value:G} {Unit}"; } }
   }
}
