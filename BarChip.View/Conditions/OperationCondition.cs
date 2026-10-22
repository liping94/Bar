using BarChip.View.Enums;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

/// <summary>公共生产参数；运行状态不写入参数文件。</summary>
public sealed class OperationCondition : BindableBase
{
   public OperationMode Mode
   {
      get;
      set { if (CanEdit) SetProperty(ref field, value); }
   }

   public string Product { get; set => SetProperty(ref field, value); } = "";
   public string Batch { get; set => SetProperty(ref field, value); } = "";
   public string Wafer { get; set => SetProperty(ref field, value); } = "";
   public int MagazineColumns { get; set => SetProperty(ref field, value); } = 2;
   public int SlotsPerColumn { get; set => SetProperty(ref field, value); } = 17;
   public int ChipsPerBar { get; set => SetProperty(ref field, value); } = 24;

   [JsonIgnore]
   public bool IsLocked
   {
      get;
      internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanEdit)); }
   }

   [JsonIgnore] public bool CanEdit => !IsLocked;
}
