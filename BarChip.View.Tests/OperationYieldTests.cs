using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.View.Enums;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestOperationYield()
    {
        WithParameterFile(path =>
        {
            FlowResources(); var services = OperationServices();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { ChipsPerBar = 3, SlotsPerColumn = 3, MagazineColumns = 1 };
            context.Condition.StationConditions.Add(OperationStation(services, 0));
            context.Condition.StationConditions.Add(OperationStation(services, 1));
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            var view = new OperationView { DataContext = page };
            var host = new Window { Content = view, Width = 1366, Height = 768, Left = -32000, Top = -32000,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
            var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            void Arrange(int width = 1366, int height = 768)
            {
                host.Width = width; host.Height = height;
                host.Measure(new Size(width, height)); host.Arrange(new Rect(0, 0, width, height)); host.UpdateLayout();
                view.Width = width; view.Height = height;
                view.Measure(new Size(width, height)); view.Arrange(new Rect(0, 0, width, height)); view.UpdateLayout();
                var frame = new DispatcherFrame();
                view.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame); view.UpdateLayout();
            }
            try
            {
                host.Show(); TrialTask(view, () => page.LoadedCommand.ExecuteAsync(null)); Arrange();
                var plot = (OperationYieldPlot)view.FindName("YieldChart");
                var area = (FrameworkElement)view.FindName("WorkArea");
                Rect Bounds() => area.TransformToAncestor(view).TransformBounds(new Rect(area.RenderSize));
                var before = Bounds();
                var trigger = (Button)view.FindName("YieldButton");
                trigger.Command.Execute(null); Arrange();
                Assert(page.IsYieldOpen && !page.HasYieldData && plot.PlotControl is null, "无判定数据的浮层实例化了 ScottPlot。");
                Assert(Bounds() == before, "良率浮层挤占工作区。");
                OperationPreview(view, "operation-yield-empty.png");
                page.SlotInput = "1-2"; page.SpecifySlotsCommand.Execute(null);
                TrialTask(view, () => page.StartCommand.ExecuteAsync(null)); Arrange();
                var stationList = (ListBox)view.FindName("StationList");
                Assert(Descendants<ListBoxItem>(stationList).All(item => item.ActualHeight <= 85)
                    && Descendants<Grid>(stationList).Where(grid => grid.Name == "StationTask").All(grid => grid.IsVisible)
                    && Descendants<TextBlock>(stationList).Count(text => text.Text == "Chip 3/3") == 2,
                    "有任务的工位卡片未紧凑显示实际 Chip 进度。");
                Assert(Descendants<ProgressBar>(stationList).Count(bar => bar.IsVisible && bar.Value == 100) == 2,
                    "工位完成测试后进度条未更新为 100%。");
                Assert(page.OkChips == 4 && page.NgChips == 2 && page.RecordCount == 12 && page.Yield == "66.7%",
                    "良率图将同一 Chip 的多工位记录重复计数。");
                Assert(plot.PlotControl?.Plot.PlottableList.Single() is ScottPlot.Plottables.Pie pie && pie.Slices.Count == 2,
                    "运行结束后浮层未自动绘制环形图。");
                page.ResultVerdict = "NG"; Arrange();
                Assert(page.OkChips == 4 && page.NgChips == 2, "结果筛选改变了全局良率。");
                OperationPreview(view, "operation-yield-donut-dark.png");
                var display = (ComboBox)view.FindName("YieldModeSelector"); display.SelectedItem = "柱状图"; Arrange();
                Assert(plot.PlotControl?.Plot.PlottableList.Single() is ScottPlot.Plottables.BarPlot bars
                    && bars.Bars.Select(b => b.Value).SequenceEqual(new double[] { 4, 2 }), "柱状图切换或柱值错误。");
                Assert(Math.Abs(plot.PlotControl!.Plot.Axes.GetLimits().HorizontalSpan - 2.4) < .01,
                    "柱状图残留环形图等比例坐标约束。");
                OperationPreview(view, "operation-yield-bars-dark.png");
                ((Button)view.FindName("YieldDismiss")).Command.Execute(null); Arrange();
                Assert(!page.IsYieldOpen && plot.PlotControl is null && Bounds() == before, "关闭浮层没有释放图表或改变布局。");

                var mode = (ComboBox)view.FindName("TestModeSelector");
                var model = (ToggleButton)view.FindName("TestModelSelector");
                var modelToggle = (IToggleProvider)new ToggleButtonAutomationPeer(model).GetPattern(PatternInterface.Toggle);
                AssertDefaultInputStyle(mode);
                mode.SelectedValue = OperationMode.Independent; Arrange();
                Assert(page.Settings!.Mode == OperationMode.Independent, "页面模式选择器没有更新配置。");
                Assert(!page.HasYieldData, "独立模式良率混入了依次模式的历史统计。");
                page.SlotInput = "3"; page.SpecifySlotsCommand.Execute(null);
                TrialTask(view, () => page.StartCommand.ExecuteAsync(null)); Arrange();
                Assert(page.OkChips == 2 && page.NgChips == 1 && page.CompletedBars == 1 && page.CompletedChips == 3,
                    "独立模式没有按当前工位统计，或将多个工位的记录相加。");
                var theme = new ThemeService(path + "-theme");
                foreach (var current in new[] { ThemeMode.Light, ThemeMode.Dark })
                {
                    TrialTask(view, () => theme.SetThemeAsync(current)); Arrange();
                    modelToggle.Toggle(); Arrange();
                    Assert(model.IsChecked == true && model.Background == view.FindResource("ControlBrush")
                        && model.Foreground == view.FindResource("TextPrimaryBrush") && model.BorderThickness == new Thickness(0),
                        "测试型号选中后改变底色或显示边框。");
                    OperationPreview(view, $"operation-model-selected-{current}.png");
                    modelToggle.Toggle(); Arrange();
                    Assert(model.IsChecked == false && model.Background == view.FindResource("ControlBrush"), "测试型号取消选中未恢复主题底色。");
                    var batchBar = (Border)view.FindName("BatchBar");
                    foreach (var input in Descendants<TextBox>(batchBar)) AssertDefaultInputStyle(input);
                    mode.IsDropDownOpen = true; Arrange();
                    AssertDefaultInputStyle(mode);
                    var popup = (Popup)mode.Template.FindName("PART_Popup", mode);
                    Assert(popup.IsOpen && popup.Child is FrameworkElement, "模式下拉没有正常展开。");
                    OperationPreview((FrameworkElement)popup.Child, $"operation-mode-{current}.png");
                    mode.IsDropDownOpen = false;
                    trigger.Command.Execute(null); display.SelectedItem = "环形图"; Arrange();
                    OperationPreview(view, $"operation-yield-donut-{current}.png");
                    display.SelectedItem = "柱状图"; Arrange();
                    Assert(plot.PlotControl?.Plot.Axes.Left.TickLabelStyle.ForeColor == ScottPlot.Color.FromHex(
                        ((SolidColorBrush)view.FindResource("TextSecondaryBrush")).Color.ToString().Substring(3)), "图表坐标颜色没有跟随主题。");
                    OperationPreview(view, $"operation-yield-bars-{current}.png");
                    page.CloseYieldCommand.Execute(null); Arrange();
                }
                foreach (var (width, height) in new[] { (1920, 1080), (1366, 768), (1200, 680), (960, 600) })
                {
                    Arrange(width, height);
                    var selectors = (FrameworkElement)view.FindName("TestSelectors");
                    var controls = (FrameworkElement)view.FindName("RunControls");
                    var selectorBounds = selectors.TransformToAncestor(view).TransformBounds(new Rect(selectors.RenderSize));
                    var controlBounds = controls.TransformToAncestor(view).TransformBounds(new Rect(controls.RenderSize));
                    Assert(!selectorBounds.IntersectsWith(controlBounds) && Math.Max(selectorBounds.Right, controlBounds.Right) < width,
                        $"{width} 下测试选择器与运行控制重叠或溢出。");
                    var buttons = Descendants<Button>(controls).ToArray();
                    Rect ButtonBounds(Button button) => button.TransformToAncestor(view).TransformBounds(new Rect(button.RenderSize));
                    var positions = buttons.Select(ButtonBounds).ToArray();
                    var modelBounds = model.TransformToAncestor(view).TransformBounds(new Rect(model.RenderSize));
                    foreach (var next in new[] { OperationMode.Sequential, OperationMode.Independent, OperationMode.Sequential })
                    {
                        mode.SelectedValue = next; Arrange(width, height);
                        Assert(buttons.Select(button => button.Content).SequenceEqual(new[] { "开始", "复测", "暂停", "继续", "停止" })
                            && positions.SequenceEqual(buttons.Select(ButtonBounds)), $"{width} 下切换模式改变了按钮文字或位置。");
                        Assert(modelBounds == model.TransformToAncestor(view).TransformBounds(new Rect(model.RenderSize)),
                            $"{width} 下切换模式导致测试型号水平移动。");
                    }
                    page.ToggleYieldCommand.Execute(null); Arrange(width, height);
                    var panel = (FrameworkElement)view.FindName("YieldPanel");
                    Assert(panel.TranslatePoint(new Point(), view).X < 30 && panel.ActualWidth < width, "良率浮层不在左上角或溢出。");
                    if (width == 1200) OperationPreview(view, "operation-yield-1200.png");
                    page.CloseYieldCommand.Execute(null); Arrange(width, height);
                }
                page.ToggleYieldCommand.Execute(null); Arrange(); page.OnNavigatedFrom(null!); Arrange();
                Assert(!page.IsYieldOpen && plot.PlotControl is null, "离开页面仍保留良率图表。");
                Assert(!errors.Messages.Any(), "良率/模式控件绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally
            {
                host.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
                System.IO.File.Delete(path + "-theme");
            }
        });
    }
}
