using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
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
   private void RebuildChartRows() => ChartRows.Replace(Charts.Chunk(ChartColumnCount).Select(charts => new OperationChartRowViewModel(charts)));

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
      if (chart is not null && Charts.Contains(chart)) ExpandedChart = chart;
   }
   /// <summary>
   /// 关闭图表。
   /// </summary>
   [RelayCommand]
   private void CloseChart() => ExpandedChart = null;
}
