using System.Windows;
using System.Windows.Controls;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class TemperatureCalibrationView : UserControl
{
    /// <summary>
    /// 初始化 TemperatureCalibrationView 实例。
    /// </summary>
    public TemperatureCalibrationView() => InitializeComponent();
    /// <summary>
    /// 在视图加载后同步布局和数据。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ViewLoaded(object sender, RoutedEventArgs e) { SetActive(); UpdateLayoutMode(); }
    /// <summary>
    /// 在视图卸载时停止观察和刷新。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ViewUnloaded(object sender, RoutedEventArgs e) { if (DataContext is TemperatureCalibrationViewModel model) model.SetActive(false); }
    /// <summary>
    /// 根据温度校准页的可见状态启停刷新。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ViewVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => SetActive();
    /// <summary>
    /// 设置当前活动状态。
    /// </summary>
    private void SetActive() { if (DataContext is TemperatureCalibrationViewModel model) model.SetActive(IsLoaded && IsVisible); }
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
        if (TemperatureColumns is null) return;
        var compact = ActualWidth < 1000;
        StatusColumn.Width = new GridLength(compact ? 0 : 1, compact ? GridUnitType.Pixel : GridUnitType.Star);
        EditorGap.Width = new GridLength(compact ? 0 : 28);
        StatusGap.Height = new GridLength(compact ? 24 : 0);
        Grid.SetColumn(TemperatureStatusPanel, compact ? 0 : 2); Grid.SetRow(TemperatureStatusPanel, compact ? 2 : 0);
        var narrow = ActualWidth < 650;
        StationsColumn.Width = new GridLength(narrow ? 1 : 220, narrow ? GridUnitType.Star : GridUnitType.Pixel);
        StationsGap.Width = new GridLength(narrow ? 0 : 12);
        StationsRow.Height = narrow ? new GridLength(175) : new GridLength(1, GridUnitType.Star);
        BodyGap.Height = new GridLength(narrow ? 12 : 0);
        BodyRow.Height = new GridLength(narrow ? 1 : 0, GridUnitType.Star);
        Grid.SetColumn(TemperatureWorkbench, narrow ? 0 : 2); Grid.SetRow(TemperatureWorkbench, narrow ? 2 : 0);
        Grid.SetColumnSpan(StationPanel, narrow ? 3 : 1); Grid.SetColumnSpan(TemperatureWorkbench, narrow ? 3 : 1);
    }
}
