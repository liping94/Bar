using BarChip.View.Enums;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   private MagazineSelectionScope _magazineSelectionScope;
   private HashSet<int> _specifiedSlots = new();

   /// <summary>分段选择器明确显示当前模式，不再通过取消两个复选框表达全部。</summary>
   public bool IsAllSelection
   {
      get => _magazineSelectionScope == MagazineSelectionScope.All;
      set { if (value) ChangeMagazineSelectionScope(MagazineSelectionScope.All); }
   }

   /// <summary>范围输入只有在指定模式下参与待测选择。</summary>
   public bool IsSpecifiedSelection
   {
      get => _magazineSelectionScope == MagazineSelectionScope.Specified;
      set
      {
         if (value) ChangeMagazineSelectionScope(MagazineSelectionScope.Specified);
      }
   }

   /// <summary>只有显式启用框选，鼠标手势才修改待测集合。</summary>
   public bool IsBoxSelection
   {
      get => _magazineSelectionScope == MagazineSelectionScope.Box;
      set
      {
         if (value) ChangeMagazineSelectionScope(MagazineSelectionScope.Box);
      }
   }

   public bool CanSpecifySlots => CanSelectBars && IsSpecifiedSelection;
   public bool CanBoxSelectMagazine => CanSelectBars && IsBoxSelection;
   public bool HasValidMagazineSelection => !IsSpecifiedSelection || _specifiedSlots.Count > 0 && string.IsNullOrEmpty(SlotSelectionError);

   /// <summary>新任务按当前指定范围取数，不能把旧任务保留的选中标记带入新范围。</summary>
   private bool IsBarIncludedInSelection(OperationBarViewModel bar)
      => HasValidMagazineSelection && bar.IsSelected && (!IsSpecifiedSelection || _specifiedSlots.Contains(bar.SlotNumber));

   /// <summary>只显示在槽位输入旁，不用全局提示打断输入。</summary>
   public string SlotSelectionError { get; private set => SetProperty(ref field, value); } = "";

   private void ChangeMagazineSelectionScope(MagazineSelectionScope scope)
   {
      if (!CanSelectBars || _magazineSelectionScope == scope) return;
      _magazineSelectionScope = scope;
      // 进入框选时清空可编辑单元，等待用户选定；运行中的范围仍由任务快照持有。
      if (scope == MagazineSelectionScope.Box)
         foreach (var bar in Bars.Where(CanSelectBar)) bar.IsSelected = false;
      ApplyMagazineSelectionScope();
      NotifyState();
   }

   /// <summary>新料盒默认全部选择。初始化尚未 Ready，不能调用受 UI 门控的全选命令。</summary>
   private void ResetMagazineSelection()
   {
      _magazineSelectionScope = MagazineSelectionScope.All;
      SlotInput = "";
      ApplyMagazineSelectionScope();
   }

   /// <summary>只更新未占用的单元，不改动已排队或执行中的 Bar。</summary>
   private void ApplyMagazineSelectionScope()
   {
      SlotSelectionError = "";
      _specifiedSlots.Clear();
      if (_magazineSelectionScope == MagazineSelectionScope.Box) return;
      HashSet<int>? specified = null;
      if (IsSpecifiedSelection)
      {
         try { specified = ParseSpecifiedSlots(); }
         catch (InvalidOperationException error)
         {
            SlotSelectionError = error.Message;
            specified = new();
         }
         _specifiedSlots = specified;
      }
      foreach (var bar in Bars.Where(CanSelectBar))
         bar.IsSelected = !IsSpecifiedSelection || specified!.Contains(bar.SlotNumber);
   }

   private HashSet<int> ParseSpecifiedSlots()
   {
      var selected = new HashSet<int>();
      var tokens = SlotInput.Replace('，', ',').Replace('、', ',')
         .Split(new[] { ',', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
      if (tokens.Length == 0)
         throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiEnterSlotNumbersEG13812"));
      foreach (var token in tokens)
      {
         var range = token.Split('-');
         if (range.Length is < 1 or > 2 || !int.TryParse(range[0], out var start)
             || !int.TryParse(range[^1], out var end) || start < 1 || end < start || end > Bars.Count)
            throw new InvalidOperationException(Language.LangService.Instance.Format("UiInvalidSlotNumber0", token));
         for (var slot = start; slot <= end; slot++) selected.Add(slot);
      }
      // 占用单元由当前任务保护，不使既有范围在测试开始后突然变成无效输入。
      if (Bars.Any(bar => selected.Contains(bar.SlotNumber) && (!bar.IsLoaded || bar.Mode != Settings?.Mode)))
         throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiSelectedSlotsIncludeEmptySlotsOrBarsThatCannot"));
      return selected;
   }
}
