using BarChip.View.Models;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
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
   public double ChartRowMaximumWidth => ChartColumnCount * 520d;
   private void RebuildChartRows() => ChartRows.Replace(Charts.Chunk(ChartColumnCount).Select(charts => new OperationChartRow(charts)));

   public OperationChartViewModel? ExpandedChart
   {
      get;
      private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsChartExpanded)); }
   }
   public bool IsChartExpanded => ExpandedChart is not null;
   public PlotViewportRequest? ExpandedChartViewport { get; private set => SetProperty(ref field, value); }
   private int _chartViewportVersion;
   [RelayCommand]
   private void ExpandChart(OperationChartViewModel? chart)
   {
      if (chart is not null && Charts.Contains(chart)) ExpandedChart = chart;
   }
   [RelayCommand]
   private void CloseChart() => ExpandedChart = null;
   [RelayCommand]
   private void ResetExpandedChart() => ExpandedChartViewport = new(++_chartViewportVersion, 0);
}
