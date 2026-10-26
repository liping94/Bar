using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class ExpandedChartViewModel(OperationChartViewModel chart, PlotTypeConfigurationService plotTypes) : BindableBase
{
    public OperationChartViewModel Chart { get; } = chart;
    public PlotTypeConfigurationService PlotTypes { get; } = plotTypes;
    public PlotViewportRequest? ViewportRequest { get; private set => SetProperty(ref field, value); }
    public Action? CloseAction { get; set; }
    private int _viewportVersion;

    [RelayCommand]
    private void ResetView() => ViewportRequest = new(++_viewportVersion, 0);

    [RelayCommand]
    private void Close() => CloseAction?.Invoke();
}
