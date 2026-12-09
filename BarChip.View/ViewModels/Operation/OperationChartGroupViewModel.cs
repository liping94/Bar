using CommunityToolkit.Mvvm.Input;
using BarChip.View.Models;

namespace BarChip.View.ViewModels.Operation;

/// <summary>
/// 工位内一个流程节点的显示组。扫描与测量点仍为独立数据实例，只减少同时创建的绘图区。
/// </summary>
public sealed class OperationChartGroupViewModel : Share.Localization.LocalizedBindableBase
{
   private OperationChartViewModel _selectedChart;
   private OperationChartViewModel? _latestChart;
   private readonly Dictionary<int, OperationSpectrumOverlap> _overlaps;

   public OperationChartGroupViewModel(IReadOnlyList<OperationChartViewModel> charts, Action<OperationChartViewModel> expand)
   {
      if (charts.Count == 0) throw new ArgumentException("图表组不能为空。", nameof(charts));
      Charts = charts;
      IsSpectrum = charts[0].IsSpectrum;
      _overlaps = IsSpectrum
         ? charts.Where(chart => chart.PointId.HasValue).GroupBy(chart => chart.ScanNumber)
            .ToDictionary(scan => scan.Key, scan => new OperationSpectrumOverlap(scan.ToArray()))
         : new();
      _selectedChart = DefaultChart(charts[0]);
      NodeId = charts[0].NodeId;
      PlotConfigId = charts[0].PlotConfigId;
      Title = charts[0].NodeName;
      ScanNumbers = charts.Select(c => c.ScanNumber).Distinct().ToArray();
      var points = charts.Where(c => c.PointId.HasValue).GroupBy(c => c.PointId!.Value)
         .Select(g => new OperationChartPointChoice(g.Key, g.First().PointName)).ToArray();
      Points = _overlaps.Count == 0 ? points : [new(Guid.Empty, "Overlap"), .. points];
      FollowCommand = new RelayCommand(Follow);
      ExpandCommand = new RelayCommand(() => expand(SelectedChart));
      ResetViewportCommand = new RelayCommand(() => ViewportRequest = new(++_viewportSequence, 0));
   }

   public Guid NodeId { get; }
   public string PlotConfigId { get; }
   public string Title { get; }
   public bool IsSpectrum { get; }
   public IReadOnlyList<OperationChartViewModel> Charts { get; }
   public IReadOnlyList<int> ScanNumbers { get; }
   public IReadOnlyList<OperationChartPointChoice> Points { get; }
   public bool ShowScanDropdown => ScanNumbers.Count > 1;
   public bool HasMultipleCharts => Charts.Count > 1 || _overlaps.Count > 0;
   public bool ShowPointTabs => IsSpectrum && Points.Count > 1;
   public bool ShowPointDropdown => !IsSpectrum && Points.Count > 1;
   public OperationChartViewModel SelectedChart
   {
      get => _selectedChart;
      private set
      {
         if (!SetProperty(ref _selectedChart, value)) return;
         RaisePropertyChanged(nameof(SelectedScanNumber));
         RaisePropertyChanged(nameof(SelectedPointId));
      }
   }
   public int SelectedScanNumber
   {
      get => SelectedChart.ScanNumber;
      set
      {
         if (!ShowScanDropdown || value == SelectedScanNumber) return;
         var chart = FindChart(value, SelectedPointId) ?? Charts.FirstOrDefault(c => c.ScanNumber == value);
         if (chart is not null) SelectManually(chart);
      }
   }
   public Guid? SelectedPointId
   {
      get => SelectedChart.PointId;
      set
      {
         if (value == SelectedPointId) return;
         var chart = FindChart(SelectedScanNumber, value);
         if (chart is not null) SelectManually(chart);
      }
   }
   public bool IsFollowing
   {
      get;
      private set
      {
         if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(FollowText));
      }
   } = true;
   [Language.LocalizedProperty]
   public string FollowText => Language.LangService.Instance.GetValue(IsFollowing ? "UiFollowChartAcquisition" : "UiResumeChartFollowing");
   public IRelayCommand FollowCommand { get; }
   public IRelayCommand ExpandCommand { get; }
   private int _viewportSequence;
   public PlotViewportRequest? ViewportRequest { get; private set => SetProperty(ref field, value); }
   public IRelayCommand ResetViewportCommand { get; }

   private OperationChartViewModel? FindChart(int scanNumber, Guid? pointId) => pointId == Guid.Empty
      ? _overlaps.GetValueOrDefault(scanNumber)?.Chart
      : Charts.FirstOrDefault(chart => chart.ScanNumber == scanNumber && chart.PointId == pointId);

   private OperationChartViewModel DefaultChart(OperationChartViewModel chart) =>
      _overlaps.GetValueOrDefault(chart.ScanNumber)?.Chart ?? chart;

   internal bool ContainsOverlap(OperationChartViewModel chart) =>
      ReferenceEquals(_overlaps.GetValueOrDefault(chart.ScanNumber)?.Chart, chart);

   internal void SyncOverlapAppearance()
   {
      foreach (var overlap in _overlaps.Values) overlap.SyncAppearance();
   }

   private void SelectManually(OperationChartViewModel chart)
   {
      IsFollowing = false;
      SelectedChart = chart;
   }
   private void Follow()
   {
      IsFollowing = true;
      SelectedChart = DefaultChart(_latestChart ?? Charts[0]);
   }
   /// <summary>跟随本组最近实际经过的图，而不是全工位当前节点或最后一个有数据的数组项。</summary>
   internal void UpdateAcquisition()
   {
      foreach (var overlap in _overlaps.Values) overlap.Update();
      _latestChart = Charts.Where(c => c.AcquisitionOrder > 0).MaxBy(c => c.AcquisitionOrder);
      if (IsFollowing && _latestChart is not null) SelectedChart = DefaultChart(_latestChart);
   }
   internal void BeginChip()
   {
      _latestChart = null;
      foreach (var overlap in _overlaps.Values)
      {
         overlap.Update();
         overlap.Chart.ResetViewport();
      }
      if (IsFollowing) SelectedChart = DefaultChart(Charts[0]);
   }

   /// <summary>
   /// 切换历史回看 Chip 后刷新组内叠加图与最近采集引用；默认保留用户当前查看的点位与扫描序号。
   /// </summary>
   internal void RefreshDisplayedChip(bool preserveSelection = true)
   {
      foreach (var overlap in _overlaps.Values)
      {
         overlap.Update();
         overlap.Chart.ResetViewport();
      }
      _latestChart = Charts.Where(c => c.AcquisitionOrder > 0).MaxBy(c => c.AcquisitionOrder);
      if (!preserveSelection && IsFollowing)
         SelectedChart = DefaultChart(_latestChart ?? Charts[0]);
   }
}

public sealed record OperationChartPointChoice(Guid Id, string Title);

