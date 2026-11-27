using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class IrVrConditionView : UserControl
{
    private IrVrPointViewModel? _doubleClickedPoint;

    public IrVrConditionView() => InitializeComponent();

    private void OnPointGridMouseDown(object sender, MouseButtonEventArgs e)
    {
        _doubleClickedPoint = e.ClickCount == 2 ? FindPointAt(e.OriginalSource, sender) : null;
        if (_doubleClickedPoint is not null) e.Handled = true;
    }

    private void OnPointGridMouseUp(object sender, MouseButtonEventArgs e)
    {
        // 双击的第二次松键后再打开表单，防止松键被识别为点击弹出框外部。
        var point = _doubleClickedPoint;
        _doubleClickedPoint = null;
        if (point is null || point != FindPointAt(e.OriginalSource, sender) || DataContext is not IrVrConditionViewModel model) return;

        e.Handled = true;
        model.EditPointCommand.Execute(point);
    }

    private void OnPointGridMouseLeave(object sender, MouseEventArgs e) => _doubleClickedPoint = null;

    private static IrVrPointViewModel? FindPointAt(object source, object grid)
    {
        for (var current = source as Visual; current is not null && current != grid;
             current = VisualTreeHelper.GetParent(current) as Visual)
        {
            if (current is ButtonBase) return null;
            if (current is DataGridRow { Item: IrVrPointViewModel point }) return point;
        }
        return null;
    }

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
