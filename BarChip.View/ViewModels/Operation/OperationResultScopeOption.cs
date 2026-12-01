using BarChip.Language;
using BarChip.Share.Localization;

namespace BarChip.View.ViewModels.Operation;

public sealed class OperationResultScopeOption(Guid? stationId, string name,
   Action<OperationResultScopeOption> select, bool resourceName = false) : LocalizedBindableBase
{
   private bool _isSelected;
   public Guid? StationId { get; } = stationId;
   [LocalizedProperty] public string Name => resourceName ? LangService.Instance.GetValue(name) : name;
   public bool IsSelected
   {
      get => _isSelected;
      // 单选按钮只提交选中项，由当前视图的 ViewModel 取消上一个选项。
      set { if (value && !_isSelected) select(this); }
   }

   internal void SetSelected(bool value) => SetProperty(ref _isSelected, value, nameof(IsSelected));
   internal OperationResultScopeOption ForSelection(Action<OperationResultScopeOption> onSelected) =>
      new(StationId, name, onSelected, resourceName);
}
