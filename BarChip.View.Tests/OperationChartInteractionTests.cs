using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BarChip.Flow;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using ScottPlot.Plottables;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestOperationChartInteraction()
    {
        WithPlotFile(path =>
        {
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var context = new AppContext(path) { Condition = OperationConfiguration(1, 12) };
            SeedOperationPlotTypes(context);
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var view = new OperationView { DataContext = page };
            using var host = ThemeHost(view);
            var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            var theme = new ThemeService(path + "-theme");
            try
            {
                Complete(() => page.LoadedCommand.ExecuteAsync(null), view);
                PlotLayout(view, 1920, 1080);
                var list = (ListBox)view.FindName("ChartList");
                var large = (OperationPlot)view.FindName("ExpandedChartPlot");
                var chart = page.Charts[0];
                var button = Descendants<Button>(list).First(b => b.Name == "ExpandChartButton");
                ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(button)
                    .GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke();
                PlotLayout(view, 1920, 1080);
                Assert(page.IsChartExpanded && large.PlotControl is null, "空图不能放大或创建了无效图表。");
                var x = Enumerable.Range(0, 101).Select(i => 850 + i * .02).ToArray();
                OperationCurveSeries Data(double offset) => new("光谱", x, x.Select(v => -65 + 55 * Math.Exp(-Math.Pow((v - 851) / .18, 2)) + offset).ToArray()) { SourceKey = "intensity" };
                foreach (var item in page.Charts) item.Series = [Data(0)];
                PlotLayout(view, 1920, 1080);
                Assert(large.PlotControl?.Plot.GetPlottables<Scatter>().Count() == 1 && ReferenceEquals(large.Series, chart.Series), "放大空图后没有跟随采样。");
                var small = Descendants<OperationPlot>(list).First(p => p.DataContext == chart);
                var smallMax = small.ConfiguredAxes!["x1"].Max;
                large.ZoomAt(240, new ScottPlot.Pixel(400, 200)); PlotLayout(view, 1920, 1080);
                var range = (large.ConfiguredAxes!["x1"].Min, large.ConfiguredAxes["x1"].Max);
                Assert(range.Max - range.Min < smallMax - small.ConfiguredAxes["x1"].Min && small.ConfiguredAxes["x1"].Max == smallMax, "放大图缩放影响了卡片。");
                chart.Series = [Data(1)]; PlotLayout(view, 1920, 1080);
                Assert(large.ConfiguredAxes["x1"].Min == range.Min && large.ConfiguredAxes["x1"].Max == range.Max && ReferenceEquals(large.Series, chart.Series), "实时采样重置放大视口或数据停止更新。");
                page.ResetExpandedChartCommand.Execute(null); PlotLayout(view, 1920, 1080);
                Assert(large.ConfiguredAxes["x1"].Max == smallMax, "重置视图未恢复数据范围。");
                PlotPreview(view, "operation-chart-expanded-dark.png");
                Complete(() => theme.SetThemeAsync(ThemeMode.Light), view); PlotLayout(view, 1920, 1080);
                PlotPreview(view, "operation-chart-expanded-light.png");
                page.CloseOverlaysCommand.Execute(null); PlotLayout(view, 1920, 1080);
                Assert(!page.IsChartExpanded && large.PlotControl is null, "关闭浮层未释放图表。");
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); PlotLayout(view, 1920, 1080);

                foreach (var width in new[] { 1920, 1366, 980 })
                {
                    PlotLayout(view, width, 1080);
                    var cards = Descendants<Border>(list).Where(b => b.Name == "ChartCardBody").ToArray();
                    Assert(cards.Length > 0 && cards.All(b => b.ActualWidth <= 520 && b.ActualHeight >= 220 && b.ActualWidth / b.ActualHeight < 1.65), "卡片过宽或比例失衡。");
                    Assert(cards.All(b => b.TranslatePoint(new Point(b.ActualWidth, 0), list).X <= list.ActualWidth + 1), "窗口缩小后右侧卡片仍保持旧宽度，发生横向裁切。");
                    Assert(page.ChartColumnCount == (width == 1920 ? 3 : width == 1366 ? 3 : 2), "列数未按可用空间调整。");
                    PlotPreview(view, $"operation-chart-cards-{width}.png");
                }
                PlotLayout(view, 700, 1080);
                Assert(page.ChartColumnCount == 1, "窄区域未切换单列。");
                PlotLayout(view, 1366, 768);
                var scroller = Descendants<ScrollViewer>(list).First(); scroller.ScrollToTop(); PlotLayout(view);
                small = Descendants<OperationPlot>(list).First(p => p.PlotControl is not null);
                var before = (small.ConfiguredAxes!["x1"].Min, small.ConfiguredAxes["x1"].Max);
                var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                small.PlotControl!.RaiseEvent(wheel); PlotLayout(view);
                Assert(wheel.Handled && scroller.VerticalOffset > 0 && small.ConfiguredAxes!["x1"].Min == before.Min && small.ConfiguredAxes["x1"].Max == before.Max, "普通滚轮同时缩放或未滚动列表。");
                var offset = scroller.VerticalOffset;
                small.HandleMouseWheel(new(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = Mouse.PreviewMouseWheelEvent }, ModifierKeys.Control); PlotLayout(view);
                Assert(scroller.VerticalOffset == offset && small.ConfiguredAxes["x1"].Max - small.ConfiguredAxes["x1"].Min < before.Max - before.Min, "Ctrl 滚轮没有缩放或同时滚动列表。");
                page.ExpandChartCommand.Execute(chart); PlotLayout(view);
                var largeSpan = large.ConfiguredAxes!["x1"].Max - large.ConfiguredAxes["x1"].Min;
                large.PlotControl!.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = Mouse.PreviewMouseWheelEvent }); PlotLayout(view);
                Assert(large.ConfiguredAxes["x1"].Max - large.ConfiguredAxes["x1"].Min < largeSpan && scroller.VerticalOffset == offset, "放大图滚轮未独立缩放。");
                page.OnNavigatedFrom(null!); PlotLayout(view);
                Assert(!page.IsChartExpanded && large.PlotControl is null, "导航离开未关闭放大图。");
                Assert(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
            }
            finally
            {
                PresentationTraceSources.DataBindingSource.Listeners.Remove(errors);
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
            }
        });
    }

    private static void TestOperationChartBounds()
    {
        var type = PlotTestFixtures.Create("BOUNDS", "多轴交互边界") with
        {
            Axes = [
                new() { Id = "x1", Direction = PlotAxisDirection.X, Position = PlotAxisPosition.Bottom, AutoRange = false, Minimum = 0, Maximum = 10 },
                new() { Id = "x2", Direction = PlotAxisDirection.X, Position = PlotAxisPosition.Top, AutoRange = false, Minimum = -20, Maximum = 20 },
                new() { Id = "y1", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Left, AutoRange = false, Minimum = 0, Maximum = 100 },
                new() { Id = "y2", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Right, AutoRange = true, Minimum = 0, Maximum = 3 }]
        };
        var control = new OperationPlot { Configuration = type, Series = [new("光功率", [1, 2, 3], [10, 20, 30]) { SourceKey = "power" }, new("电压", [1, 2, 3], [1, 2, 3]) { SourceKey = "voltage" }] };
        using var host = ThemeHost(control); PlotLayout(control, 800, 500);
        var plot = control.PlotControl!.Plot;
        void Render() { using var image = plot.GetImage(800, 500); }
        void CheckBounds()
        {
            foreach (var definition in type.Axes.Where(a => !a.AutoRange))
            {
                var axis = control.ConfiguredAxes![definition.Id];
                Assert(axis.Min >= definition.Minimum && axis.Max <= definition.Maximum && axis.Max > axis.Min, $"{definition.Id} 超出手动边界。");
            }
        }
        Render();
        for (var i = 0; i < 20; i++) { control.ZoomAt(-120, new(100, 400)); Render(); CheckBounds(); }
        Assert(control.ConfiguredAxes!["y2"].Max > 3, "自动范围轴被错误限制。");
        for (var i = 0; i < 5; i++) { control.ZoomAt(120, new(400, 250)); Render(); CheckBounds(); }
        var y = control.ConfiguredAxes["y1"]; var span = y.Max - y.Min;
        y.Range.Set(-100, -100 + span); Render(); CheckBounds();
        Assert(y.Min == 0 && Math.Abs(y.Max - span) < 1e-8, "平移到下边界改变缩放跨度。");
        y.Range.Set(200, 200 + span); Render(); CheckBounds();
        Assert(y.Max == 100 && Math.Abs(y.Max - y.Min - span) < 1e-8, "平移到上边界改变缩放跨度。");
        // ScottPlot 自身平移、框选、自动缩放最终都经真实渲染规则约束。
        plot.Axes.AutoScale(); Render(); CheckBounds();
        control.ViewportRequest = new(1, 100); Render(); CheckBounds();
        control.ViewportRequest = new(2, 0); PlotLayout(control, 800, 500); Render(); CheckBounds();
        type = type with { Axes = type.Axes.Select(a => a with { AutoRange = true }).ToArray() };
        control.Configuration = type; PlotLayout(control, 800, 500);
        control.ConfiguredAxes!["y1"].Range.Set(-500, 500); Render();
        Assert(control.ConfiguredAxes["y1"].Min == -500 && control.ConfiguredAxes["y1"].Max == 500 && !plot.Axes.Rules.OfType<ConfiguredAxisBounds>().Any(), "切换自动范围残留旧边界。");
    }
}
