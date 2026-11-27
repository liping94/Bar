namespace BarChip.View.ViewModels.Operation;

/// <summary>按可读宽度分行的工位集合；每个工位内部保留自己的节点图表组。</summary>
public sealed record OperationStationChartRowViewModel(IReadOnlyList<OperationStationViewModel> Stations)
{
   // 同排工位使用相同的上下分界。该排没有此类曲线时，把空间留给另一类。
   public bool HasOtherCharts { get; } = Stations.Any(station => station.OtherCharts.Groups.Count > 0);
   public bool HasSpectrumCharts { get; } = Stations.Any(station => station.SpectrumCharts.Groups.Count > 0);
}
