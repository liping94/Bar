using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class ExpandedChartView : UserControl
{
    /// <summary>
    /// 初始化 ExpandedChartView 实例。
    /// </summary>
    public ExpandedChartView() => InitializeComponent();

    /// <summary>
    /// 在控件加载后连接数据和界面事件。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnLoaded(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (IsLoaded && IsVisible) CloseExpandedChartButton.Focus();
    }));

    /// <summary>
    /// 处理控件的快捷键和键盘导航。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || DataContext is not ExpandedChartViewModel model) return;
        e.Handled = true;
        model.CloseCommand.Execute(null);
    }
}
