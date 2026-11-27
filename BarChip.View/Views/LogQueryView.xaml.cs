using System.Windows;
using System.Windows.Controls;
using Prism.Regions;

namespace BarChip.View.Views;

/// <summary>日志查询视图。窄窗口内将详情移到列表下方，查询与选择均由 ViewModel 管理。</summary>
[RegionMemberLifetime(KeepAlive = false)]
public partial class LogQueryView : UserControl
{
    public LogQueryView()
    {
        InitializeComponent();
        Workspace.SizeChanged += (_, _) => ArrangePanels();
        DetailPanel.IsVisibleChanged += (_, _) => ArrangePanels();
    }

    private void ArrangePanels()
    {
        var width = Workspace.ActualWidth;
        if (width <= 0) return;
        var stacked = width < 830;
        DetailPanel.Width = stacked ? double.NaN : Math.Clamp(width * 0.30, 300, 420);
        DetailPanel.Margin = stacked ? new Thickness(0, 9, 0, 0) : new Thickness(9, 0, 0, 0);
        Grid.SetRow(DetailPanel, stacked ? 1 : 0);
        Grid.SetColumn(DetailPanel, stacked ? 0 : 2);
        Grid.SetColumnSpan(DetailPanel, stacked ? 3 : 1);
        StackedDetailRow.Height = stacked && DetailPanel.Visibility == Visibility.Visible
            ? new GridLength(0.9, GridUnitType.Star) : new GridLength(0);
        GroupPanel.Width = stacked ? Math.Clamp(width * 0.30, 145, 210) : 225;
    }
}
