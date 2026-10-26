using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class CalibrationView : UserControl
{
    private readonly List<DataGridTextColumn> _wavelengthColumns = new();
    public CalibrationView() => InitializeComponent();

    private async void ViewLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is CalibrationViewModel model) await model.InitializeAsync();
        UpdateLayoutMode();
    }
    private void ViewDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CalibrationViewModel oldModel) PropertyChangedEventManager.RemoveHandler(oldModel, ModelPropertyChanged, "");
        if (e.NewValue is CalibrationViewModel newModel) PropertyChangedEventManager.AddHandler(newModel, ModelPropertyChanged, "");
        UpdateLayoutMode();
    }
    private void ModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CalibrationViewModel.Range) or nameof(CalibrationViewModel.ShowWorkbench) or nameof(CalibrationViewModel.WavelengthColumnCount))
            UpdateLayoutMode();
    }
    private void ViewSizeChanged(object sender, SizeChangedEventArgs e) => UpdateLayoutMode();

    private void UpdateLayoutMode()
    {
        if (Workspace is null || DataContext is not CalibrationViewModel model) return;
        if (_wavelengthColumns.Count != model.WavelengthColumnCount)
        {
            foreach (var column in _wavelengthColumns) StationGrid.Columns.Remove(column);
            _wavelengthColumns.Clear();
            for (var i = 0; i < model.WavelengthColumnCount; i++)
            {
                var header = new TextBlock { Text = $"λ{i + 1}\nnm", TextAlignment = TextAlignment.Right, FontSize = 11 };
                header.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                var column = new DataGridTextColumn
                {
                    Header = header, Binding = new Binding($"[{i}]"), MinWidth = 74,
                    Width = new DataGridLength(1, DataGridLengthUnitType.Star), ElementStyle = (Style)FindResource("CalCellText")
                };
                _wavelengthColumns.Add(column); StationGrid.Columns.Insert(6 + i, column);
            }
        }
        var keyVisibility = model.Range == CalibrationRange.Compensation ? Visibility.Collapsed : Visibility.Visible;
        var offsetVisibility = model.Range == CalibrationRange.Key ? Visibility.Collapsed : Visibility.Visible;
        foreach (var column in new[] { FrontColumn, BackColumn, VoltageColumn }) column.Visibility = keyVisibility;
        foreach (var column in new[] { ThresholdColumn, ResistanceColumn }.Concat(_wavelengthColumns))
            column.Visibility = offsetVisibility;
        var stacked = model.ShowWorkbench && ActualWidth < 1080;
        WorkbenchColumn.Width = new GridLength(model.ShowWorkbench && !stacked ? Math.Clamp(ActualWidth * .34, 430, 560) : 0);
        WorkbenchGap.Width = new GridLength(model.ShowWorkbench && !stacked ? 12 : 0);
        StackGap.Height = new GridLength(stacked ? 12 : 0);
        StackRow.Height = stacked ? new GridLength(1.25, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(WorkbenchPanel, stacked ? 0 : 2);
        Grid.SetRow(WorkbenchPanel, stacked ? 2 : 0);
    }
    private void StationDoubleClick(object sender, MouseButtonEventArgs e) => OpenClickedStation(e.OriginalSource as DependencyObject);
    private void StationClicked(object sender, MouseButtonEventArgs e) => OpenClickedStation(e.OriginalSource as DependencyObject);
    private void OpenClickedStation(DependencyObject? target)
    {
        while (target is not null && target is not DataGridRow) target = VisualTreeHelper.GetParent(target);
        if (target is DataGridRow && DataContext is CalibrationViewModel model) model.OpenStationCommand.Execute(null);
    }
    private void StationKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not CalibrationViewModel model) return;
        model.OpenStationCommand.Execute(null); e.Handled = true;
    }
}
