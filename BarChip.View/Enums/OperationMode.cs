namespace BarChip.View.Enums;

public enum OperationMode { Sequential, Independent }

public sealed record OperationModeItem(OperationMode Value, string Name);

public static class OperationModes
{
   public static IReadOnlyList<OperationModeItem> All { get; } = new[]
   {
      new OperationModeItem(OperationMode.Sequential, "依次测试"),
      new OperationModeItem(OperationMode.Independent, "独立测试")
   };
}
