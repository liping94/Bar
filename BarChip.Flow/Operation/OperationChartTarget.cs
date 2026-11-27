namespace BarChip.Flow.Operation;

/// <summary>本次工位运行中可按配置名称选取的一张采集图。</summary>
public sealed record OperationChartTarget(string Key, string Title, string ChartTypeName,
   string NodeName, int ScanNumber, string? PointName);
