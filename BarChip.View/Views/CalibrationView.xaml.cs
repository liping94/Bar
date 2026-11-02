using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.Enums;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class CalibrationView : UserControl
{
    private readonly List<DataGridTextColumn> _wavelengthColumns = new();
    /// <summary>
    /// 初始化 CalibrationView 实例。
    /// </summary>
    public CalibrationView() => InitializeComponent();

    /// <summary>
    /// 在视图加载后同步布局和数据。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private async void ViewLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is CalibrationViewModel model) await model.InitializeAsync();
        UpdateLayoutMode();
    }
    /// <summary>
    /// 在数据上下文切换后重新绑定视图模型。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ViewDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CalibrationViewModel oldModel) PropertyChangedEventManager.RemoveHandler(oldModel, ModelPropertyChanged, "");
        if (e.NewValue is CalibrationViewModel newModel) PropertyChangedEventManager.AddHandler(newModel, ModelPropertyChanged, "");
        UpdateLayoutMode();
    }
    /// <summary>
    /// 在视图模型属性变化后刷新工作区布局。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CalibrationViewModel.Range) or nameof(CalibrationViewModel.ShowWorkbench) or nameof(CalibrationViewModel.WavelengthColumnCount))
            UpdateLayoutMode();
    }
    /// <summary>
    /// 根据视图尺寸变化重新安排布局。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ViewSizeChanged(object sender, SizeChangedEventArgs e) => UpdateLayoutMode();

    /// <summary>
    /// 根据可用尺寸调整页面布局模式。
    /// </summary>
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
    /// <summary>
    /// 通过双击打开工位工作区。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void StationDoubleClick(object sender, MouseButtonEventArgs e) => OpenClickedStation(e.OriginalSource as DependencyObject);
    /// <summary>
    /// 处理工位卡片的单击选择。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void StationClicked(object sender, MouseButtonEventArgs e) => OpenClickedStation(e.OriginalSource as DependencyObject);
    /// <summary>
    /// 打开鼠标所在工位的校准工作区。
    /// </summary>
    /// <param name="target">鼠标点击位置对应的界面对象。</param>
    private void OpenClickedStation(DependencyObject? target)
    {
        while (target is not null && target is not DataGridRow) target = VisualTreeHelper.GetParent(target);
        if (target is DataGridRow && DataContext is CalibrationViewModel model) model.OpenStationCommand.Execute(null);
    }
    /// <summary>
    /// 通过键盘选择或打开工位。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void StationKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not CalibrationViewModel model) return;
        model.OpenStationCommand.Execute(null); e.Handled = true;
    }
}
