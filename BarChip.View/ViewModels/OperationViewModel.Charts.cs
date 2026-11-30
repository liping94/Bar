using BarChip.View.ViewModels.Operation;
using BarChip.View.Utils;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
   /// <summary>工位列按可用宽度排列；聚焦工位只改变布局，不停止其它工位。</summary>
   public OperationCollection<OperationStationChartRowViewModel> StationChartRows { get; } = new();
   public int StationChartColumnCount
   {
      get;
      internal set
      {
         if (!SetProperty(ref field, Math.Clamp(value, 1, 4))) return;
         RebuildStationChartRows();
      }
   } = 2;
   public double StationChartMinimumWidth { get; private set => SetProperty(ref field, value); } = 350;
   public OperationStationViewModel? FocusedChartStation
   {
      get;
      private set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(IsStationChartFocused));
         UpdateStationChartMinimumWidth();
         RebuildStationChartRows();
      }
   }
   public bool IsStationChartFocused => FocusedChartStation is not null;
   public int ChartStationCount => Stations.Count(s => s.ChartGroups.Count > 0);
   public int VisibleStationColumnCount
   {
      get
      {
         if (FocusedChartStation is not null) return 1;
         // 四个工位放不下整排时，优先组成两排等宽卡片。
         if (ChartStationCount == 4 && StationChartColumnCount == 3) return 2;
         return Math.Max(1, Math.Min(StationChartColumnCount, ChartStationCount));
      }
   }
   [RelayCommand]
   private void ToggleStationChartFocus(OperationStationViewModel? station)
   {
      if (station is { ChartGroups.Count: > 0 } && Stations.Contains(station))
         FocusedChartStation = ReferenceEquals(FocusedChartStation, station) ? null : station;
   }
   private void UpdateStationChartMinimumWidth()
   {
      IEnumerable<OperationStationViewModel> stations = FocusedChartStation is { } focused ? new[] { focused } : Stations;
      var yAxes = stations.SelectMany(station => station.Charts)
         .Select(chart => chart.ConfigurationSnapshot?.Axes.Count(axis => axis.Visible
            && axis.Direction == Models.PlotAxisDirection.Y) ?? 1).DefaultIfEmpty(1).Max();
      StationChartMinimumWidth = 350 + Math.Max(0, yAxes - 1) * 24;
   }

   private void RebuildStationChartRows()
   {
      if (FocusedChartStation is not null && (!Stations.Contains(FocusedChartStation) || FocusedChartStation.ChartGroups.Count == 0)) FocusedChartStation = null;
      // 空工位保留在顶部运行卡片中，图表区只给真正配置了图表的工位分配空间。
      var visible = FocusedChartStation is { } focused ? new[] { focused } : Stations.Where(s => s.ChartGroups.Count > 0).ToArray();
      var rows = visible.Chunk(VisibleStationColumnCount).Select(s => new OperationStationChartRowViewModel(s)).ToArray();
      if (StationChartRows.Count != rows.Length || !StationChartRows.Zip(rows).All(p => p.First.Stations.SequenceEqual(p.Second.Stations)
         && p.First.HasOtherCharts == p.Second.HasOtherCharts && p.First.HasSpectrumCharts == p.Second.HasSpectrumCharts))
         StationChartRows.Replace(rows);
      // 数据刷新时布局不变就不发送尺寸通知，避免连续采样触发整页重新布局。
      if (_reportedStationColumns != VisibleStationColumnCount)
      { _reportedStationColumns = VisibleStationColumnCount; RaisePropertyChanged(nameof(VisibleStationColumnCount)); }
      if (_reportedStationCount != ChartStationCount)
      { _reportedStationCount = ChartStationCount; RaisePropertyChanged(nameof(ChartStationCount)); }
   }
   private int _reportedStationColumns, _reportedStationCount;
   /// <summary>
   /// 图表分栏数。
   /// </summary>
   public int ChartColumnCount
   {
      get;
      internal set
      {
         if (!SetProperty(ref field, Math.Clamp(value, 1, 3))) return;
         RaisePropertyChanged(nameof(ChartRowMaximumWidth));
         RebuildChartRows();
      }
   } = 2;
   /// <summary>
   /// 图表行的最大宽度。
   /// </summary>
   public double ChartRowMaximumWidth => ChartColumnCount * 520d;
   /// <summary>
   /// 重新构建图表行集合。
   /// </summary>
   private void RebuildChartRows()
   {
      var rows = Charts.Chunk(ChartColumnCount).Select(charts => new OperationChartRowViewModel(charts)).ToArray();
      if (ChartRows.Count == rows.Length && ChartRows.Zip(rows).All(p => p.First.Charts.SequenceEqual(p.Second.Charts))) return;
      ChartRows.Replace(rows);
   }

   /// <summary>
   /// 当前放大的图表。
   /// </summary>
   public OperationChartViewModel? ExpandedChart
   {
      get;
      private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsChartExpanded)); }
   }
   /// <summary>
   /// 是否正在放大显示图表。
   /// </summary>
   public bool IsChartExpanded => ExpandedChart is not null;
   /// <summary>
   /// 打开所选图表的放大窗口。
   /// </summary>
   /// <param name="chart">图表。</param>
   [RelayCommand]
   private void ExpandChart(OperationChartViewModel? chart)
   {
      if (chart is not null && CanExpandChart(chart)) ExpandedChart = chart;
   }
   private bool CanExpandChart(OperationChartViewModel chart) => Charts.Contains(chart)
      || (DetailTab == 0 && Stations.Any(station => station.ChartGroups.Any(group =>
         group.ContainsOverlap(chart) && Charts.Contains(group.Charts[0]))));
   /// <summary>
   /// 关闭图表。
   /// </summary>
   [RelayCommand]
   private void CloseChart() => ExpandedChart = null;
}
