using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Views;

public partial class IrVrConditionView : UserControl
{
    public IrVrConditionView() => InitializeComponent();

    // 窄窗口让扫描区移到列表下方，切换仅改变布局，编辑器和绑定继续复用。
    private void OnWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 1070;
        Grid.SetColumnSpan(PointCard, stacked ? 2 : 1);
        Grid.SetRow(ScanArea, stacked ? 1 : 0);
        Grid.SetColumn(ScanArea, stacked ? 0 : 1);
        Grid.SetColumnSpan(ScanArea, stacked ? 2 : 1);
        ScanArea.Margin = stacked ? new Thickness(0, 10, 0, 0) : new Thickness(10, 0, 0, 0);
    }

    private void OnScanCardsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 500;
        Grid.SetColumnSpan(IrCard, stacked ? 2 : 1);
        Grid.SetRow(VrCard, stacked ? 1 : 0);
        Grid.SetColumn(VrCard, stacked ? 0 : 1);
        Grid.SetColumnSpan(VrCard, stacked ? 2 : 1);
        IrCard.Margin = stacked ? new Thickness(0) : new Thickness(0, 0, 4, 0);
        VrCard.Margin = stacked ? new Thickness(0, 8, 0, 0) : new Thickness(4, 0, 0, 0);
    }
}
