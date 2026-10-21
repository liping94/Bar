using BarChip.Common.Models;
using BarChip.View.Conditions;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using System.IO;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public abstract partial class CalcBaseViewModel : BindableBase
{
   public bool PopupExpanded
   {
      get;
      set => SetProperty(ref field, value);
   }

   public ConditionItem Condition { get; }

   // 可选项属于编辑界面，不需要保存整个列表。
   public ObservableCollection<FuncItem> FuncItems { get; } = new();

   public ObservableCollection<AddFunItem> AddFunItems { get; } = [];

   public bool HasFunction => FuncItems.Count > 0;

   protected CalcBaseViewModel(ConditionItem? model = null)
   {
      Condition = model ?? new ConditionItem();
      Condition.ConditionItems ??= [];
   }
   protected void InitializeOptions(
      IEnumerable<FuncItem>? funcItems,
      IEnumerable<AddFunItem>? addFunItems)
   {
      var savedMode = Condition.Func?.FuncMode;

      FuncItems.Clear();
      AddFunItems.Clear();

      foreach (var item in funcItems ?? Enumerable.Empty<FuncItem>())
         FuncItems.Add(item);

      foreach (var item in addFunItems ?? Enumerable.Empty<AddFunItem>())
         AddFunItems.Add(item);

      if (savedMode is null)
      {
         // 新卡片才使用默认算法。
         Condition.Func = FuncItems.FirstOrDefault();
      }
      else
      {
         // 反序列化出来的 Func 与 FuncItems 中的对象不是同一实例。
         // 按算法标识匹配，才能让 SelectedItem 正确反显。
         Condition.Func = FuncItems.FirstOrDefault(
                             item => item.FuncMode == savedMode.Value)
                          ?? throw new InvalidDataException(
                             $"卡片“{Condition.Title}”的算法 {savedMode} 不在可选列表中。");
      }

      RaisePropertyChanged(nameof(HasFunction));
   }

   public abstract ConditionBaseItem GenerateItem(AddFunItem item);

   [RelayCommand]
   public void AddSection(AddFunItem? item)
   {
      if (item is null)
         return;
      var section = GenerateItem(item);
      // 使用已有最大序号，避免删除中间项后产生重复序号。
      var nextIndex = Condition.ConditionItems
         .Select(row => row.Index)
         .DefaultIfEmpty(-1)
         .Max() + 1;

      section.Index = nextIndex;
      section.Name ??= $"{Condition.AddInfo?.Type}{nextIndex}";
      // 直接修改保存用的集合。
      Condition.ConditionItems.Add(section);
      PopupExpanded = false;
   }

   [RelayCommand]
   private void DeleteItem(ConditionBaseItem? item)
   {
      if (item is not null)
         Condition.ConditionItems.Remove(item);
   }
}
