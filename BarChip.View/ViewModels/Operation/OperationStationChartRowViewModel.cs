namespace BarChip.View.ViewModels.Operation;

/// <summary>按可读宽度分行的工位集合；每个工位内部保留自己的节点图表组。</summary>
public sealed record OperationStationChartRowViewModel(IReadOnlyList<OperationStationViewModel> Stations);
