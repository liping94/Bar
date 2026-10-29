namespace BarChip.View.Enums;

public enum OperationMode { Sequential, Independent }

/// <summary>
/// 运行模式的选项值和显示名称。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Name">名称。</param>
public sealed record OperationModeItem(OperationMode Value, string Name);

public static class OperationModes
{
   /// <summary>
   /// 全部条目。
   /// </summary>
   public static IReadOnlyList<OperationModeItem> All { get; } = new[]
   {
      new OperationModeItem(OperationMode.Sequential, BarChip.Language.LangService.Instance.GetValue("UiSequentialTesting")),
      new OperationModeItem(OperationMode.Independent, BarChip.Language.LangService.Instance.GetValue("UiIndependentTesting"))
   };
}
