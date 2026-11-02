namespace BarChip.View.ViewModels.Operation;

/// <summary>
/// 生产页同一行中展示的图表集合。
/// </summary>
/// <param name="Charts">图表集合。</param>
public sealed record OperationChartRowViewModel(IReadOnlyList<OperationChartViewModel> Charts);
