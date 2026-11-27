using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using System.IO;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public abstract partial class CalcBaseViewModel : Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 弹出菜单是否展开。
   /// </summary>
   public bool PopupExpanded
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 测试条件。
   /// </summary>
   public ConditionItem Condition { get; }

   // 可选项属于编辑界面，不需要保存整个列表。
   /// <summary>
   /// 计量算法项集合。
   /// </summary>
   public ObservableCollection<FuncItem> FuncItems { get; } = [];

   /// <summary>
   /// 可添加的算法项。
   /// </summary>
   public ObservableCollection<AddFunItem> AddFunItems { get; } = [];

   /// <summary>
   /// 是否已选择计量算法。
   /// </summary>
   public bool HasFunction => FuncItems.Count > 0;

   /// <summary>
   /// 初始化 CalcBaseViewModel 实例。
   /// </summary>
   /// <param name="model">型号或编辑模型。</param>
   protected CalcBaseViewModel(ConditionItem? model = null)
   {
      Condition = model ?? new ConditionItem();
      Condition.ConditionItems ??= [];
   }
   /// <summary>
   /// 初始化计量卡片支持的算法选项。
   /// </summary>
   /// <param name="funcItems">计量算法项集合。</param>
   /// <param name="addFunItems">可添加的算法项。</param>
   protected void InitializeOptions(
      IEnumerable<FuncItem>? funcItems,
      IEnumerable<AddFunItem>? addFunItems)
   {
      var savedMode = Condition.Func?.FuncMode;

      FuncItems.Clear();
      AddFunItems.Clear();

      foreach (var item in funcItems ?? [])
         FuncItems.Add(item);

      foreach (var item in addFunItems ?? [])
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
                             Language.LangService.Instance.Format("UiAlgorithm1InCard0IsNotAvailable", Condition.Title, savedMode));
      }

      RaisePropertyChanged(nameof(HasFunction));
   }

   /// <summary>
   /// 根据当前算法选项创建计量参数项。
   /// </summary>
   /// <param name="item">当前条目。</param>
   /// <returns>根据当前算法创建的计量参数项。</returns>
   public abstract ConditionBaseItem GenerateItem(AddFunItem item);

   /// <summary>
   /// 添加计量算法的计算区间。
   /// </summary>
   /// <param name="item">当前条目。</param>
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
      section.Name ??= $"{Condition.Type}{nextIndex}";
      // 直接修改保存用的集合。
      Condition.ConditionItems.Add(section);
      PopupExpanded = false;
   }

   /// <summary>
   /// 删除当前条目。
   /// </summary>
   /// <param name="item">当前条目。</param>
   [RelayCommand]
   private void DeleteItem(ConditionBaseItem? item)
   {
      if (item is not null)
         Condition.ConditionItems.Remove(item);
   }
}
