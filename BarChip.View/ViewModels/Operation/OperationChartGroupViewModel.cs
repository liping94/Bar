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

   public OperationChartGroupViewModel(IReadOnlyList<OperationChartViewModel> charts, Action<OperationChartViewModel> expand)
   {
      if (charts.Count == 0) throw new ArgumentException("图表组不能为空。", nameof(charts));
      Charts = charts;
      _selectedChart = charts[0];
      NodeId = charts[0].NodeId;
      PlotConfigId = charts[0].PlotConfigId;
      Title = charts[0].NodeName;
      ScanNumbers = charts.Select(c => c.ScanNumber).Distinct().ToArray();
      Points = charts.Where(c => c.PointId.HasValue).GroupBy(c => c.PointId!.Value)
         .Select(g => new OperationChartPointChoice(g.Key, g.First().PointName)).ToArray();
      FollowCommand = new RelayCommand(Follow);
      ExpandCommand = new RelayCommand(() => expand(SelectedChart));
      ResetViewportCommand = new RelayCommand(() => ViewportRequest = new(++_viewportSequence, 0));
   }

   public Guid NodeId { get; }
   public string PlotConfigId { get; }
   public string Title { get; }
   public IReadOnlyList<OperationChartViewModel> Charts { get; }
   public IReadOnlyList<int> ScanNumbers { get; }
   public IReadOnlyList<OperationChartPointChoice> Points { get; }
   public bool HasMultipleScans => ScanNumbers.Count > 1;
   public bool HasMultipleCharts => Charts.Count > 1;
   public bool HasPoints => Points.Count > 0;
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
         if (value == SelectedScanNumber) return;
         var chart = Charts.FirstOrDefault(c => c.ScanNumber == value && c.PointId == SelectedPointId)
            ?? Charts.FirstOrDefault(c => c.ScanNumber == value);
         if (chart is not null) SelectManually(chart);
      }
   }
   public Guid? SelectedPointId
   {
      get => SelectedChart.PointId;
      set
      {
         if (value == SelectedPointId) return;
         var chart = Charts.FirstOrDefault(c => c.ScanNumber == SelectedScanNumber && c.PointId == value);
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

   private void SelectManually(OperationChartViewModel chart)
   {
      IsFollowing = false;
      SelectedChart = chart;
   }
   private void Follow()
   {
      IsFollowing = true;
      SelectedChart = _latestChart ?? Charts[0];
   }
   /// <summary>跟随本组最近实际经过的图，而不是全工位当前节点或最后一个有数据的数组项。</summary>
   internal void UpdateAcquisition()
   {
      _latestChart = Charts.Where(c => c.AcquisitionOrder > 0).MaxBy(c => c.AcquisitionOrder);
      if (IsFollowing && _latestChart is not null) SelectedChart = _latestChart;
   }
   internal void BeginChip()
   {
      _latestChart = null;
      if (IsFollowing) SelectedChart = Charts[0];
   }
}

public sealed record OperationChartPointChoice(Guid Id, string Name);

