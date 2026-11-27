using BarChip.Flow.Operation;
using BarChip.View.Models;

namespace BarChip.View.ViewModels.Operation;

/// <summary>同一工位、节点和扫描轮次的光谱点合成一张只用于显示的图。</summary>
internal sealed class OperationSpectrumOverlap
{
   private readonly IReadOnlyList<OperationChartViewModel> _points;
   private readonly Dictionary<Guid, string> _labels;

   internal OperationSpectrumOverlap(IReadOnlyList<OperationChartViewModel> points)
   {
      _points = points;
      var first = points[0];
      var duplicateNames = points.GroupBy(point => point.PointName)
         .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
      _labels = points.ToDictionary(point => point.PointId!.Value, point => duplicateNames.Contains(point.PointName)
         ? $"#{point.PointPosition + 1} · {point.PointName}" : point.PointName);
      var title = $"{first.NodeName} · Overlap";
      Chart = new($"{first.Key}:overlap", title, first.Subtitle, first.XLabel, first.YLabel)
      {
         PlotTypes = first.PlotTypes, PlotConfigId = first.PlotConfigId,
         StationName = first.StationName, StationLabelColor = first.StationLabelColor,
         NodeId = first.NodeId, ScanNumber = first.ScanNumber, PointId = Guid.Empty,
         IsSpectrum = true, OverlapTraces = Array.Empty<OperationOverlapTrace>(),
         ComparisonEnabled = false
      };
      SyncAppearance();
      Update();
   }

   internal OperationChartViewModel Chart { get; }

   internal void SyncAppearance()
   {
      Chart.StationLabelColor = _points[0].StationLabelColor;
      Chart.HistoricalConfiguration = _points[0].HistoricalConfiguration;
   }

   internal void Update()
   {
      // 每次从当前 Chip 快照取曲线，避免上一个点、轮次或 Chip 的数据混进来。
      var traces = _points.SelectMany(point =>
      {
         var pointId = point.PointId!.Value;
         return point.Series.Select(series => new OperationOverlapTrace(point.PointPosition, _labels[pointId], series, pointId));
      }).ToArray();
      if (!Chart.OverlapTraces!.SequenceEqual(traces)) Chart.OverlapTraces = traces;
      var states = _points.Select(point => point.AcquisitionState).ToHashSet();
      Chart.AcquisitionError = string.Join(Environment.NewLine, _points
         .Where(point => !string.IsNullOrEmpty(point.AcquisitionError))
         .Select(point => $"{_labels[point.PointId!.Value]} · {point.AcquisitionError}"));
      Chart.AcquisitionState = states switch
      {
         _ when states.Contains(OperationChartState.Acquiring) => OperationChartState.Acquiring,
         _ when states.Contains(OperationChartState.Pending) => OperationChartState.Pending,
         _ when states.Contains(OperationChartState.Failed) => OperationChartState.Failed,
         _ when states.Contains(OperationChartState.Cancelled) => OperationChartState.Cancelled,
         _ when Chart.HasData => OperationChartState.Completed,
         _ when states.Contains(OperationChartState.Empty) => OperationChartState.Empty,
         _ => OperationChartState.Skipped
      };
      Chart.IsMeasurementComplete = Chart.AcquisitionState is not (OperationChartState.Pending or OperationChartState.Acquiring);
   }
}
