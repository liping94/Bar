using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Views;

public partial class QualificationView : UserControl
{
    public QualificationView() => InitializeComponent();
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
