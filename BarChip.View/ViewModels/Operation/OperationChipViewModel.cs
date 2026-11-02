namespace BarChip.View.ViewModels.Operation;

/// <summary>
/// 初始化 OperationChipViewModel 实例。
/// </summary>
/// <param name="number">数值或序号。</param>
public sealed class OperationChipViewModel(int number) : Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 数值或序号。
   /// </summary>
   public int Number { get; } = number;
   /// <summary>
   /// 显示标签。
   /// </summary>
   public string Label => Number.ToString("00");
   /// <summary>
   /// 测试判定。
   /// </summary>
   public string Verdict { get; internal set => SetProperty(ref field, value); } = Language.LangService.Instance.GetValue("UiPending");
   /// <summary>
   /// 测试记录集合。
   /// </summary>
   public Dictionary<Guid, OperationResultRowViewModel> Records { get; } = new();
}
