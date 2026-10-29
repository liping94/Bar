using Prism.Mvvm;
using BarChip.Hardware.Abstractions;
using Newtonsoft.Json;

namespace BarChip.View.Models;

/// <summary>工位基本信息及设备配置。</summary>
public class StationInfoBase : BindableBase
{
   public string? Description { get; set => SetProperty(ref field, value); }
   public string? Prefix { get; set => SetProperty(ref field, value); }
   public int Index { get; set => SetProperty(ref field, value); }

   /// <summary>工位设备的唯一配置来源；每台设备通过稳定的记录 ID 和 Key 标识。</summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public List<StationDeviceBinding> DeviceBindings
   {
      get;
      set => SetProperty(ref field, value ?? new());
   } = new();
}
