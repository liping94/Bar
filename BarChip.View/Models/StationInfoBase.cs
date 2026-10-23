using Prism.Mvvm;
using BarChip.Hardware.Abstractions;
using Newtonsoft.Json;

namespace BarChip.View.Models;

/// <summary>
/// 工位基本信息的编辑草稿，只包含本弹窗允许修改的字段。
/// </summary>
public class StationInfoBase : BindableBase
{
   /// <summary>
   /// 描述
   /// </summary>
   public string? Description
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 前缀标识
   /// </summary>
   public string? Prefix
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 索引
   /// </summary>
   public int Index
   {
      get;
      set => SetProperty(ref field, value);
   }

   private List<StationDeviceBinding>? _deviceBindings;
   private bool _bindingsAssigned;
   private Guid? _legacySource, _legacySpectrum, _legacyMotion;

   /// <summary>新集合（含显式空集合）优先于旧单值字段；设备连接配置仍在全局硬件目录。</summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public List<StationDeviceBinding> DeviceBindings
   {
      get => _deviceBindings ??= StationDeviceKeys.FromLegacy(_legacySource, _legacySpectrum, _legacyMotion).ToList();
      set
      {
         _bindingsAssigned = true;
         if (!SetProperty(ref _deviceBindings, value ?? new())) return;
         RaisePropertyChanged(nameof(SourceMeterId));
         RaisePropertyChanged(nameof(SpectrometerId));
         RaisePropertyChanged(nameof(MotionControllerId));
      }
   }

   // 只读入旧文件，不再写出旧字段，也不让 JSON 属性顺序覆盖新的集合。
   [JsonProperty("SourceMeterId")] private Guid? LegacySource { set => _legacySource = value; }
   [JsonProperty("SpectrometerId")] private Guid? LegacySpectrum { set => _legacySpectrum = value; }
   [JsonProperty("MotionControllerId")] private Guid? LegacyMotion { set => _legacyMotion = value; }

   [System.Runtime.Serialization.OnDeserialized]
   private void RestoreLegacy(System.Runtime.Serialization.StreamingContext context)
   {
      if (!_bindingsAssigned) _deviceBindings = StationDeviceKeys.FromLegacy(_legacySource, _legacySpectrum, _legacyMotion).ToList();
   }

   // 保留单设备调用方的源码兼容；正式多设备入口为 DeviceBindings。
   [JsonIgnore] public Guid? SourceMeterId { get => LegacyId(StationDeviceKeys.SourceMeter); set => SetLegacyId(StationDeviceKeys.SourceMeter, StationDeviceKinds.SourceMeter, "源表", value); }
   [JsonIgnore] public Guid? SpectrometerId { get => LegacyId(StationDeviceKeys.Spectrometer); set => SetLegacyId(StationDeviceKeys.Spectrometer, StationDeviceKinds.Spectrometer, "光谱仪", value); }
   [JsonIgnore] public Guid? MotionControllerId { get => LegacyId(StationDeviceKeys.MotionController); set => SetLegacyId(StationDeviceKeys.MotionController, StationDeviceKinds.MotionController, "运动控制", value); }

   private Guid? LegacyId(string key) => DeviceBindings.FirstOrDefault(b => b.Key == key)?.DeviceId;
   private void SetLegacyId(string key, StationDeviceKinds kind, string alias, Guid? id)
   {
      var bindings = DeviceBindings.ToList();
      var old = bindings.FirstOrDefault(b => b.Key == key);
      bindings.RemoveAll(b => b.Key == key);
      if (id is { } value && value != Guid.Empty)
         bindings.Add(old is null ? new(Guid.NewGuid(), key, alias, kind, value) : old with { DeviceId = value });
      DeviceBindings = bindings;
   }

}
