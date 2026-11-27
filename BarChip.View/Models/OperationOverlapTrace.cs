using BarChip.Flow.Operation;

namespace BarChip.View.Models;

/// <summary>重叠图中的一条显示曲线，保留原始数据键和数组，按测量点区分颜色。</summary>
public readonly record struct OperationOverlapTrace(int PointPosition, string PointName, OperationCurveSeries Curve,
    Guid PointId = default);
