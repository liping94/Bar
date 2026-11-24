namespace BarChip.Flow.Operation;

/// <summary>单张运行图表的采集状态，与整颗 Chip 的完成状态分开记录。</summary>
public enum OperationChartState { Pending, Acquiring, Completed, Empty, Failed, Cancelled, Skipped }

/// <summary>
/// 图表的最近一次采集进度。Order 按实际执行顺序递增，分支、重复扫描和点重排都不依赖列表顺序。
/// </summary>
public sealed record OperationChartProgress(OperationChartState State, long Order, string? Error = null);
