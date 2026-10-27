using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Views;

public partial class QualificationView : UserControl
{
    /// <summary>
    /// 初始化 QualificationView 实例。
    /// </summary>
    public QualificationView() => InitializeComponent();
    /// <summary>
    /// 根据视图尺寸变化重新安排布局。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Groups is null) return;
        var stacked = ActualWidth < 1040;
        LivColumn.Width = new GridLength(1, GridUnitType.Star);
        GroupGap.Width = new GridLength(stacked ? 0 : 12);
        OsaColumn.Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        GroupRowGap.Height = new GridLength(stacked ? 12 : 0);
        OsaRow.Height = stacked ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(OsaPanel, stacked ? 0 : 2);
        Grid.SetRow(OsaPanel, stacked ? 2 : 0);
    }
}
