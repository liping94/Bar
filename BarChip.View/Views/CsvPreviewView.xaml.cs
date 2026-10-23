using System.Windows.Controls;
using System.Windows.Data;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class CsvPreviewView : UserControl
{
    public CsvPreviewView() => InitializeComponent();
    private void PreviewColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (DataContext is not CsvDesignerViewModel model || !int.TryParse(e.PropertyName.AsSpan(1), out var index) || index >= model.Headings.Count) { e.Cancel = true; return; }
        e.Column.Header = model.Headings[index];
        if (e.Column is DataGridTextColumn text) text.Binding = new Binding("[" + e.PropertyName + "]");
    }
}
