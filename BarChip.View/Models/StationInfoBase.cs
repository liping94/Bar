using Prism.Mvvm;
using BarChip.Hardware.Abstractions;
using Newtonsoft.Json;

namespace BarChip.View.Models;

/// <summary>工位基本信息及设备配置。</summary>
public class StationInfoBase : BindableBase
{
   public string? Description { get; set => SetProperty(ref field, value); }
   /// <summary>工位是否参与当前型号的生产和日常操作。</summary>
   public bool IsEnabled { get; set => SetProperty(ref field, value); } = true;
   public string? Prefix { get; set => SetProperty(ref field, value); }
   public int Index
   {
      get;
      set
      {
         if (SetProperty(ref field, value) && _labelColor is null) RaisePropertyChanged(nameof(LabelColor));
      }
   }

   private string? _labelColor;
   /// <summary>工位名称标签的颜色，以十六进制字符串随工位保存。</summary>
   public string LabelColor
   {
      get => _labelColor ?? StationLabelColors.ForIndex(Index);
      set => SetProperty(ref _labelColor, value);
   }

   /// <summary>工位设备的唯一配置来源；每台设备通过稳定的记录 ID 和 Key 标识。</summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public List<StationDeviceBinding> DeviceBindings
   {
      get;
      set => SetProperty(ref field, value ?? new());
   } = new();

   /// <summary>六种用途中已配置的源表通道，引用工位内的设备绑定。</summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public List<StationSourceAssignment> SourceAssignments
   {
      get;
      set => SetProperty(ref field, value ?? new());
   } = new();

   /// <summary>
   /// 从源配置复制工位基础属性与设备引用；集合整体替换以触发绑定通知。
   /// </summary>
   public void CopyFrom(StationInfoBase source)
   {
      ArgumentNullException.ThrowIfNull(source);
      var previousColor = _labelColor;
      Description = source.Description;
      IsEnabled = source.IsEnabled;
      Prefix = source.Prefix;
      Index = source.Index;
      _labelColor = source._labelColor;
      if (!string.Equals(previousColor, _labelColor, StringComparison.Ordinal))
         RaisePropertyChanged(nameof(LabelColor));
      DeviceBindings = source.DeviceBindings.ToList();
      SourceAssignments = source.SourceAssignments.ToList();
   }

   /// <summary>创建指定工位配置类型的独立副本。</summary>
   public T CloneAs<T>() where T : StationInfoBase, new()
   {
      var copy = new T();
      copy.CopyFrom(this);
      return copy;
   }
}
