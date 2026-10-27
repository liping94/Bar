using BarChip.View.Enums;
using System.Collections.ObjectModel;
using System.IO;
using Newtonsoft.Json;
using Prism.Mvvm;

namespace BarChip.View.Conditions;

/// <summary>
/// 公共生产参数；运行状态不写入参数文件。
/// </summary>
public sealed class OperationCondition : BindableBase
{
   /// <summary>
   /// 生产任务的运行模式。
   /// </summary>
   public OperationMode Mode
   {
      get;
      set { if (CanEdit) SetProperty(ref field, value); }
   }

   /// <summary>
   /// 产品信息。
   /// </summary>
   [System.ComponentModel.DisplayName("产品")] public string Product { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 生产批次。
   /// </summary>
   [System.ComponentModel.DisplayName("批次")] public string Batch { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 晶圆信息。
   /// </summary>
   [System.ComponentModel.DisplayName("晶圆")] public string Wafer { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 料盒显示列数。
   /// </summary>
   public int MagazineColumns { get; set => SetProperty(ref field, value); } = 2;
   /// <summary>
   /// 每列包含的槽位数。
   /// </summary>
   public int SlotsPerColumn { get; set => SetProperty(ref field, value); } = 17;
   /// <summary>
   /// 每根 Bar 的芯片数量。
   /// </summary>
   public int ChipsPerBar { get; set => SetProperty(ref field, value); } = 24;
   /// <summary>
   /// 料盒类型集合。
   /// </summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<MagazineTypeCondition> MagazineTypes { get; set; } = new();
   /// <summary>
   /// 当前料盒类型的标识。
   /// </summary>
   public Guid? SelectedMagazineTypeId { get; set; }

   /// <summary>
   /// 迁移并规范化料盒配置。
   /// </summary>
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

   /// <summary>
   /// 是否禁止编辑。
   /// </summary>
   [JsonIgnore, System.ComponentModel.Browsable(false)]
   public bool IsLocked
   {
      get;
      internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanEdit)); }
   }

   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   [JsonIgnore, System.ComponentModel.Browsable(false)] public bool CanEdit => !IsLocked;
}
