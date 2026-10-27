using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BarChip.Common.Models;
using BarChip.Flow;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using HandyControl.Tools.Extension;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void RenderOperation(FrameworkElement view, string path)
    {
        var area = new Rect(0, 0, view.ActualWidth, view.ActualHeight);
        var brush = new VisualBrush(view) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area, Stretch = Stretch.Fill };
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen()) drawing.DrawRectangle(brush, null, area);
        var bitmap = new RenderTargetBitmap((int)area.Width, (int)area.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path); encoder.Save(output);
    }

    private static void OperationPreview(FrameworkElement view, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_FLOW_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory); RenderOperation(view, Path.Combine(directory, name));
    }

    private static ProcessCondition OperationConfiguration(int stations, int points)
    {
        var condition = new ProcessCondition { OperationCondition = new() { Product = "DFB-1310", Batch = "LOT-20261022", Wafer = "W08" } };
        for (var i = 0; i < stations; i++)
        {
            var station = new StationCondition { Info = new() { Index = i, Description = $"工位 {i + 1:00}" } };
            station.FlowConfiguration = FlowConfiguration.CreateEmpty();
            station.FlowConfiguration.Nodes.Add(new() { ActionId = "builtin.osa", Name = "光谱扫描" });
            for (var p = 0; p < points; p++) station.SpectralCondition!.ConditionItems.Add(new SingleConditionWithIth
                { Name = $"光谱 {p + 1:00}", Value = 100 + p * 50 });
            condition.StationConditions.Add(station);
        }
        return condition;
    }

    private static void TestOperationLoading()
    {
        WithParameterFile(path =>
        {
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var factory = new OperationTestFactory();
            var gate = new TaskCompletionSource<ProcessCondition>(TaskCreationOptions.RunContinuationsAsynchronously);
            var context = new AppContext(path, () => gate.Task);
            var page = new OperationViewModel(context, factory, hardware);
            var view = new OperationView { DataContext = page, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var host = new Window { Width = 1920, Height = 1080, Content = view, Left = -32000, Top = -32000,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false };
            try
            {
                host.Show();
                TrialTask(view, async () =>
                {
                    await Task.Delay(150);
                    Assert(page.IsLoading && !page.CanEdit && !page.StartCommand.CanExecute(null), "配置未就绪时允许操作。");
                    Assert(((Grid)view.FindName("LoadingSkeleton")).IsVisible && OperationPlot.LiveCount == 0, "慢配置时未展示轻量骨架。");
                    view.Width = 1920; view.Height = 1080; host.Width = 1920; host.Height = 1080;
                    host.Measure(new Size(1920, 1080)); host.Arrange(new Rect(0, 0, 1920, 1080)); host.UpdateLayout();
                    view.Measure(new Size(1920, 1080)); view.Arrange(new Rect(0, 0, 1920, 1080)); view.UpdateLayout();
                    OperationPreview(view, "operation-wpf-skeleton.png");
                    var loading = page.LoadedCommand.ExecuteAsync(null);
                    await Task.Delay(20);
                    page.OnNavigatedFrom(null!);
                    gate.SetResult(OperationConfiguration(8, 4));
                    await loading;
                    SeedOperationPlotTypes(context);
                    Assert(page.Stations.Count == 0 && page.Bars.Count == 0, "离开页面后旧加载回调发布了数据。");
                    page.OnNavigatedTo(null!); await page.LoadedCommand.ExecuteAsync(null);
                    Assert(page.IsReady && page.Stations.Count == 8 && factory.Created == 0, "重新进入不能恢复初始化或提前创建了执行服务。");
                    var original = page.Bars[0]; await page.LoadedCommand.ExecuteAsync(null);
                    Assert(ReferenceEquals(original, page.Bars[0]), "重复 Loaded 重建了数据。");

                    foreach (var stationCount in new[] { 0, 8, 32, 100 })
                    foreach (var points in new[] { 0, 4, 32 })
                    {
                        var sampleContext = new AppContext(path) { Condition = OperationConfiguration(stationCount, points) };
                        await sampleContext.InitParam;
                        if (sampleContext.Condition!.StationConditions.FirstOrDefault() is { } station)
                            await sampleContext.GetPlotTypes(station.Id).SaveAsync(PlotTestFixtures.Create("SPECTRUM", "SPECTRUM", "SPECTRUM") with { ActionIds = ["builtin.osa"] });
                        var sample = new OperationViewModel(sampleContext, factory, hardware);
                        await sample.LoadedCommand.ExecuteAsync(null);
                        Assert(sample.IsReady && sample.Stations.Count == stationCount && sample.Charts.Count == (stationCount == 0 ? 0 : points), "工位或光谱点数量不来自配置。");
                    }
                    var attempts = 0;
                    var retry = new OperationViewModel(new AppContext(path, () => ++attempts == 1
                        ? Task.FromException<ProcessCondition>(new IOException("测试读取失败")) : Task.FromResult(OperationConfiguration(2, 4))), factory, hardware);
                    view.DataContext = retry;
                    await retry.LoadedCommand.ExecuteAsync(null);
                    Assert(!retry.IsLoading && retry.LoadError.Contains("测试读取失败") && !retry.OpenSettingsCommand.CanExecute(null), "失败后仍停留骨架或允许设置。");
                    await retry.RetryCommand.ExecuteAsync(null);
                    Assert(retry.IsReady && retry.LoadError == "" && retry.Stations.Count == 2, "失败重试没有重新读取配置。");
                });
            }
            finally { host.Close(); }
        });
    }

    private static void TestOperationSettings()
    {
        WithParameterFile(path =>
        {
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var context = new AppContext(path) { Condition = OperationConfiguration(8, 4) };
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var view = new OperationView { DataContext = page };
            var host = new Window { Content = new HandyControl.Controls.DialogContainer { Child = view }, Width = 1366, Height = 768,
                Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false };
            HandyControl.Controls.Dialog.SetToken(host, "HomePage");
            var account = AccountInfo.Instance.User;
            var permissionSession = PermissionTestSession.Active;
            permissionSession.Grant("settings-operator", "Test.Operation.Stations", "Test.Operation.Magazine", "Test.Operation.Results");
            var testOperator = permissionSession.User("operator", "settings-operator");
            testOperator.DisplayName = "操作员甲"; permissionSession.Store.UpsertUser(testOperator);
            AccountInfo.Instance.User = testOperator;
            try
            {
                host.Show();
                TrialTask(view, async () =>
                {
                    await page.LoadedCommand.ExecuteAsync(null);
                    Assert(page.OperatorName == "操作员甲", "操作员未读取登录账号。");
                    var bars = page.Bars.ToArray(); var selected = page.Bars[0]; selected.IsSelected = true;
                    var same = page.CreateSettingsDraft(); await same.SaveCommand.ExecuteAsync(null);
                    Assert(same.Result && page.Bars.SequenceEqual(bars) && selected.IsSelected, "无规格变更仍换盒或丢失选择。");
                    var invalid = page.CreateSettingsDraft(); invalid.Chips = "not-a-number";
                    await invalid.SaveCommand.ExecuteAsync(null);
                    Assert(invalid.ErrorMessage.Length > 0 && page.Settings!.ChipsPerBar == 24, "非法输入污染配置。");
                    using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        var failed = page.CreateSettingsDraft(); failed.Chips = "48";
                        await failed.SaveCommand.ExecuteAsync(null);
                        Assert(!failed.Result && failed.ErrorMessage.Contains("保存") && failed.Chips == "48" && page.Settings!.ChipsPerBar == 24 && page.Bars.SequenceEqual(bars), "保存失败未保留草稿或回滚配置。");
                    }
                    var changed = page.CreateSettingsDraft(); changed.Chips = "1000";
                    await changed.SaveCommand.ExecuteAsync(null);
                    Assert(changed.Result && page.Bars[0].ChipCount == 1000 && page.Bars[0].Id != selected.Id, "修改规格未建立新盒。");
                    var readOnly = new OperationSettingsViewModel(page.Settings!, true, _ => throw new Exception("不可保存"));
                    Assert(!readOnly.SaveCommand.CanExecute(null) && !readOnly.CanEdit, "运行期间设置不是只读。");

                    view.UpdateLayout();
                    var workspace = (Grid)view.FindName("WorkArea");
                    Rect Bounds() => new(workspace.TranslatePoint(new Point(), view), workspace.RenderSize);
                    var before = Bounds();
                    page.OpenSettingsCommand.Execute(null);
                    await AwaitTrial(() => Descendants<OperationSettingsView>(host).Any(editor => editor.IsVisible));
                    view.UpdateLayout(); Assert(before == Bounds(), "打开设置改变工作区尺寸。");
                    var dialogView = Descendants<OperationSettingsView>(host).Single();
                    var draft = (OperationSettingsViewModel)dialogView.DataContext; draft.Rows = "99";
                    OperationPreview(host, "operation-wpf-settings.png");
                    draft.CloseCommand.Execute(null);
                    Assert(!page.IsMagazineSettingsOpen, "取消未关闭料盒设置浮层。");
                    view.UpdateLayout(); Assert(before == Bounds() && page.Settings!.SlotsPerColumn == 17, "关闭设置移动工作区或提交了取消的草稿。");
                });
            }
            finally { AccountInfo.Instance.User = account; HandyControl.Controls.Dialog.SetToken(host, null); host.Close(); }
        });
    }

    private static void TestOperationPlotVirtualization()
    {
        WithParameterFile(path =>
        {
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var context = new AppContext(path) { Condition = OperationConfiguration(32, 32) };
            SeedOperationPlotTypes(context);
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var view = new OperationView { DataContext = page };
            var host = new Window { Content = view, Width = 1366, Height = 768, Left = -32000, Top = -32000,
                ShowActivated = false, ShowInTaskbar = false };
            try
            {
                host.Show();
                TrialTask(view, async () =>
                {
                    await page.LoadedCommand.ExecuteAsync(null); await Task.Delay(60);
                    var list = (ListBox)view.FindName("ChartList");
                    Assert(page.ChartRows.Count == (32 + page.ChartColumnCount - 1) / page.ChartColumnCount && Descendants<OperationPlot>(list).Count() < 12 && !Descendants<ScottPlot.WPF.WpfPlot>(list).Any(), "空图未虚拟化或实例化了 ScottPlot。");
                    var data = new[] { new OperationCurveSeries("记录", new[] { 1d, 2, 3 }, new[] { 4d, 5, 6 }) };
                    foreach (var chart in page.Charts) chart.Series = data;
                    await Task.Delay(100);
                    var plots = Descendants<OperationPlot>(list).Where(p => p.PlotControl is not null).ToArray();
                    Assert(plots.Length is > 0 and < 12, "有数据时没有按可见区域创建图表。");
                    var first = plots[0]; var before = first.DrawCount;
                    first.XLabel = "电流"; first.YLabel = "功率"; first.LineBrush = Brushes.MediumPurple; first.Surface = Brushes.Black;
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Assert(first.DrawCount == before + 1, "同一帧的属性变化产生重复绘制。");
                    var scroller = Descendants<ScrollViewer>(list).First(); scroller.ScrollToBottom();
                    await Task.Delay(100);
                    Assert(!Descendants<OperationPlot>(list).Any(p => p.PlotControl is not null && p.DataContext == page.Charts[0]), "滚出视口的图表未释放。");
                    Assert(Descendants<OperationPlot>(list).Any(p => p.PlotControl is not null && p.DataContext == page.Charts[31]), "最后一个配置点滚入后未创建图表。");
                    Assert(OperationPlot.LiveCount < 12, "滚动后图表实例不断累计。");
                    view.Visibility = Visibility.Hidden; await Task.Delay(40);
                    Assert(OperationPlot.LiveCount == 0, "隐藏图表仍保留 ScottPlot。");
                    view.Visibility = Visibility.Visible; await Task.Delay(60);
                    Assert(OperationPlot.LiveCount > 0, "重新显示没有恢复最新数据。");
                });
            }
            finally { host.Close(); }
        });
    }

    private static void TestOperationHardwareLoading()
    {
        WithParameterFile(path =>
        {
            using var gate = new ManualResetEventSlim(false);
            var factory = new HardwareTestFactory { BlockOpen = gate, Started = new(TaskCreationOptions.RunContinuationsAsynchronously), Failure = new TimeoutException("测试连接超时") };
            using var hardware = new HardwareService(path, factory);
            var condition = OperationConfiguration(1, 4);
            var device = ValidHardware(); device.AutoConnect = true;
            condition.StationConditions[0].Info!.SourceMeterId = device.Id;
            var page = new OperationViewModel(new AppContext(path + "-param") { Condition = condition }, new OperationTestFactory(), hardware);
            TrialTask(new Grid(), async () =>
            {
                Assert(await hardware.SaveAsync(device), "硬件夹具保存失败。");
                var connect = hardware.ConnectOnStartupAsync();
                try
                {
                    await factory.Started.Task;
                    await page.LoadedCommand.ExecuteAsync(null);
                    await Task.Delay(20);
                    Assert(page.IsReady && !connect.IsCompleted && page.Stations[0].Devices.Contains("连接中"), "首页等待设备连接完成。");
                }
                finally { gate.Set(); }
                await connect;
                Assert(page.IsReady && page.Stations[0].Devices.Contains("测试连接超时"), "连接失败阻断首页或没有更新设备提示。");
            });
        });
    }
}
