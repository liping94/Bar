using System.Windows;
using System.Windows.Controls;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class ProductionHistoryView : UserControl
{
    public ProductionHistoryView() => InitializeComponent();
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ProductionHistoryViewModel model) model.RefreshCommand.Execute(null);
    }
}
