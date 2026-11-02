using BarChip.View.Services.Plots;
using BarChip.View.Models;
using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 ExpandedChartViewModel 实例。
/// </summary>
/// <param name="chart">图表。</param>
/// <param name="plotTypes">曲线类型配置。</param>
public partial class ExpandedChartViewModel(OperationChartViewModel chart, PlotTypeConfigurationService? plotTypes) : BindableBase
{
    /// <summary>
    /// 图表。
    /// </summary>
    public OperationChartViewModel Chart { get; } = chart;
    /// <summary>
    /// 曲线类型配置。
    /// </summary>
    public PlotTypeConfigurationService? PlotTypes { get; } = plotTypes;
    /// <summary>
    /// 图表视口调整请求。
    /// </summary>
    public PlotViewportRequest? ViewportRequest { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 关闭窗口的回调。
    /// </summary>
    public Action? CloseAction { get; set; }
    private int _viewportVersion;

    /// <summary>
    /// 重置放大图表的显示范围。
    /// </summary>
    [RelayCommand]
    private void ResetView() => ViewportRequest = new(++_viewportVersion, 0);

    /// <summary>
    /// 关闭放大的曲线窗口。
    /// </summary>
    [RelayCommand]
    private void Close() => CloseAction?.Invoke();
}
