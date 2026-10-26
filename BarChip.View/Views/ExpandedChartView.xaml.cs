using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class ExpandedChartView : UserControl
{
    public ExpandedChartView() => InitializeComponent();

    private void OnLoaded(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (IsLoaded && IsVisible) CloseExpandedChartButton.Focus();
    }));

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || DataContext is not ExpandedChartViewModel model) return;
        e.Handled = true;
        model.CloseCommand.Execute(null);
    }
}
