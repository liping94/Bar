using BarChip.View.Enums;
using System.Collections.ObjectModel;
using System.IO;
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
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<MagazineTypeCondition> MagazineTypes { get; set; } = new();
   public Guid? SelectedMagazineTypeId { get; set; }

   public void NormalizeMagazines()
   {
      MagazineTypes ??= new();
      if (MagazineTypes.Count == 0)
         MagazineTypes.Add(new() { Rows = SlotsPerColumn, Columns = MagazineColumns, SlotCount = checked(SlotsPerColumn * MagazineColumns) });
      var ids = new HashSet<Guid>(); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var type in MagazineTypes)
      {
         if (type is null) throw new InvalidDataException("料盒类型中存在空项。");
         type.Validate();
         if (!ids.Add(type.Id) || !names.Add(type.Name.Trim())) throw new InvalidDataException("料盒类型的名称或 ID 重复。");
      }
      if (SelectedMagazineTypeId is null) SelectedMagazineTypeId = MagazineTypes[0].Id;
      var selected = MagazineTypes.SingleOrDefault(t => t.Id == SelectedMagazineTypeId)
         ?? throw new InvalidDataException("选中的料盒类型不存在。");
      MagazineColumns = selected.Columns; SlotsPerColumn = selected.Rows;
   }

   [JsonIgnore]
   public bool IsLocked
   {
      get;
      internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanEdit)); }
   }

   [JsonIgnore] public bool CanEdit => !IsLocked;
}
