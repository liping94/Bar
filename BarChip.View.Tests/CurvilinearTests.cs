using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;
using BarChip.Flow;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Prism.Regions;
using ScottPlot.Plottables;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void WithPlotFile(Action<string> action) => WithParameterFile(path =>
    {
        try { action(path); }
        finally
        {
            foreach (var suffix in new[] { "-plot-types", "-plot-types.tmp", "-theme" }) File.Delete(path + suffix);
        }
    });

    private static void PlotLayout(FrameworkElement root, int width = 1366, int height = 768)
    {
        root.Width = width; root.Height = height;
        if (Window.GetWindow(root) is { } window)
        {
            window.WindowStyle = WindowStyle.None; window.ResizeMode = ResizeMode.NoResize;
            window.MinWidth = width; window.MinHeight = height; window.Width = width; window.Height = height;
        }
        root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame); root.UpdateLayout();
    }

    private static void PlotPreview(FrameworkElement root, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_PLOT_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory); RenderOperation(root, Path.Combine(directory, name));
    }

    private static void TestCurvilinearLibrary()
    {
        WithPlotFile(path =>
        {
            var store = new PlotTypeConfigurationService(path + "-plot-types");
            var root = new Border(); Complete(store.InitializeAsync, root);
            Assert(store.GetAll().Count == 0 && !File.Exists(path + "-plot-types"), "首次加载不应生成或保存任何配置。");
            File.WriteAllText(path + "-plot-types", "{\"Version\":1,\"Types\":[]}");
            var empty = new PlotTypeConfigurationService(path + "-plot-types"); Complete(empty.InitializeAsync, root);
            Assert(empty.GetAll().Count == 0, "已保存的空配置库必须保持为空。");
            var draft = PlotTypeTemplates.Create("LIV", "LIV 特性曲线", "LIV");
            draft.Axes[0] = draft.Axes[0] with { Title = "独立快照", Maximum = 240, AutoRange = false };
            Assert(store.Find("LIV") is null, "新建草稿不应提前进入配置库。");
            var notifications = 0; store.Changed += (_, _) => notifications++;
            PlotTypeDefinition? saved = null;
            Complete(async () => saved = await store.SaveAsync(draft), root);
            Assert(notifications == 1 && saved!.Revision == 1 && store.GetAll().Count == 1, "保存应只提交用户创建的类型并通知引用图表。");
            var isolated = store.Find("LIV")!;
            isolated.Axes[0] = isolated.Axes[0] with { Title = "不能污染已保存值" };
            Assert(store.Find("LIV")!.Axes[0].Title == "独立快照", "读取快照污染了已保存配置。");
            var restored = new PlotTypeConfigurationService(path + "-plot-types"); Complete(restored.InitializeAsync, root);
            Assert(restored.Find("LIV")!.Axes[0].Maximum == 240 && !restored.Find("LIV")!.Axes[0].AutoRange, "重启丢失轴参数。");
            AssertThrows<InvalidOperationException>(() => Complete(() => store.SaveAsync(draft), root));
            using (var locked = new FileStream(path + "-plot-types", FileMode.Open, FileAccess.Read, FileShare.Read))
                AssertThrows<IOException>(() => Complete(() => store.SaveAsync(saved! with { Name = "不能提交" }), root));
            Assert(store.Find("LIV")!.Name == saved!.Name && notifications == 1, "保存失败改变了生效参数或发出更新。");
            var invalid = saved with { Series = [saved.Series[0] with { YAxisId = "missing" }] };
            AssertThrows<ArgumentException>(() => Complete(() => store.SaveAsync(invalid), root));
            Assert(!File.ReadAllText(path + "-plot-types").Contains("PreviewData"), "类型库不应持久化预览数据。");
            File.WriteAllText(path+"-plot-types","broken-json");
            var broken=new PlotTypeConfigurationService(path+"-plot-types");
            AssertThrows<InvalidDataException>(()=>Complete(broken.InitializeAsync,root));
            Assert(File.ReadAllText(path+"-plot-types")=="broken-json","损坏配置文件被默认类型覆盖。");
        });
    }

    private static void CreatePlotDraft(CurvilinearViewModel page, string template)
    {
        page.NewTypeCommand.Execute(null);
        page.SelectedTemplate = template;
        page.ConfirmTypeCommand.Execute(null);
    }

    private static void TestCurvilinearDrafts()
    {
        WithPlotFile(path =>
        {
            var page = new CurvilinearViewModel(new AppContext(path)); var root = new Border();
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            Assert(page.Types.Count == 0 && page.SelectedType is null && page.PreviewSeries.Count == 0, "首次进入编辑器必须为空。");
            page.NewTypeCommand.Execute(null); page.SelectedTemplate = "LIV"; page.CloseDialogsCommand.Execute(null);
            Assert(page.Types.Count == 0, "取消模板选择不应创建配置。");
            page.NewTypeCommand.Execute(null); page.TypeId = "CUSTOM"; page.TypeName = "空白类型"; page.ConfirmTypeCommand.Execute(null);
            Assert(page.SelectedType!.Axes.Count == 0 && page.SelectedType.Series.Count == 0, "空白配置不应自动填充坐标轴或 Series。");
            page.ConfirmDiscardCommand.Execute(null);
            Assert(page.Types.Count == 0 && page.SelectedType is null && page.PreviewConfiguration is null, "撤销最后一个草稿应恢复空状态。");
            CreatePlotDraft(page, "LIV");
            var liv = page.SelectedType!; var first = page.SelectedAxis!;
            first.Minimum = "-";
            Assert(!page.SaveCommand.CanExecute(null) && first.Minimum == "-", "无效输入应保留在草稿并阻止保存。");
            CreatePlotDraft(page, "EA"); page.SelectedType = liv;
            Assert(page.SelectedAxis!.Minimum == "-", "切换类型丢失未完成的输入。");
            first.Minimum = "0"; page.AddAxisCommand.Execute("X"); var x2 = page.SelectedAxis!;
            page.AddAxisCommand.Execute("Y"); var y3 = page.SelectedAxis!;
            liv.Series[0].XAxisId = x2.Id; liv.Series[0].YAxisId = y3.Id;
            Assert(page.PreviewConfiguration!.Axes.Length == 5, "不能添加超过双 Y 轴的配置。");
            page.DeleteAxisCommand.Execute(null); Assert(page.IsDeleteAxisOpen, "被使用的轴删除前必须迁移绑定。");
            page.ReplacementAxis = liv.YAxes.First(); page.ConfirmDeleteAxisCommand.Execute(null);
            Assert(!liv.Axes.Contains(y3) && liv.Series[0].YAxisId == page.ReplacementAxis.Id, "迁移或删除坐标轴失败。");
            page.CopySeriesCommand.Execute(null); var copy = page.SelectedSeries!;
            Assert(liv.Series.Count == 3 && copy.SourceKey == liv.Series[0].SourceKey, "复制 Series 应复用数据键并独立设置样式。");
            page.SelectedSeries = copy; page.DeleteSeriesCommand.Execute(null);
            Complete(() => page.SaveCommand.ExecuteAsync(null), root);
            Assert(!liv.IsDirty && page.Store.Find("LIV")!.Axes.Length == 4, "配置保存失败。");
            page.CopyTypeCommand.Execute(null); page.TypeId = "LIV_TEST"; page.TypeName = "复用测试"; page.ConfirmTypeCommand.Execute(null);
            Assert(page.SelectedType!.ConfigId == "LIV_TEST" && page.SelectedType.IsDirty, "复制类型失败。");
            page.SelectedType.Axes[0].Title = "副本标题";
            Assert(liv.Axes[0].Title != "副本标题", "复制类型仍共享可变轴编辑器。");
            page.ConfirmDiscardCommand.Execute(null);
            Assert(page.Types.All(t => t.ConfigId != "LIV_TEST"), "撤销新草稿未移除类型。");
        });
    }

    private static void TestCurvilinearRendering()
    {
        WithPlotFile(path =>
        {
            var store = new AppContext(path).PlotTypes;
            var panel = new StackPanel();
            Complete(() => store.SaveAsync(PlotTypeTemplates.Create("LIV", "LIV 特性曲线", "LIV")), panel);
            OperationCurveSeries Source(double offset) => new("数据", [0, 1, 2], [offset, offset + 1, offset + 2]) { SourceKey = "power" };
            var a = new OperationPlot { Width = 600, Height = 280, ConfigurationService = store, ConfigurationId = "LIV", Series = [Source(1)] };
            var b = new OperationPlot { Width = 600, Height = 280, ConfigurationService = store, ConfigurationId = "LIV", Series = [Source(100)] };
            panel.Children.Add(a); panel.Children.Add(b);
            using var host = new HwndSource(new HwndSourceParameters("PlotConsumers") { Width = 1366, Height = 768, PositionX = -32000, PositionY = -32000, WindowStyle = unchecked((int)0x80000000) });
            host.RootVisual = panel; PlotLayout(panel); Complete(store.InitializeAsync, panel); PlotLayout(panel);
            Assert(a.ConfiguredAxes!["y1"].Max < 10 && b.ConfiguredAxes!["y1"].Min > 90, "共用配置的图表必须按自己的数据独立设置范围。");
            var config = store.Find("LIV")!;
            config = config with { Axes = [.. config.Axes, new() { Id = "x2", Direction = PlotAxisDirection.X, Position = PlotAxisPosition.Top, Title = "附加 X", AutoRange = false, Minimum = -10, Maximum = 10 }, new() { Id = "y3", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Left, Title = "附加 Y", AutoRange = false, Minimum = -20, Maximum = 20, AutomaticTicks = false, TickInterval = 5, MinorDivisions = 5 }], Series = [config.Series[0] with { XAxisId = "x2", YAxisId = "y3", Width = 4, Color = "#E58FA8", LineStyle = PlotLineStyle.DashDot, Marker = PlotMarker.Diamond }] };
            Complete(() => store.SaveAsync(config), panel); PlotLayout(panel);
            Assert(a.ConfiguredAxes!.Count == 5 && b.ConfiguredAxes!.Count == 5, "类型保存后没有通知所有图表。");
            var line = a.PlotControl!.Plot.GetPlottables<Scatter>().Single();
            Assert(ReferenceEquals(line.Axes.XAxis, a.ConfiguredAxes["x2"]) && ReferenceEquals(line.Axes.YAxis, a.ConfiguredAxes["y3"]) && line.LineWidth == 4, "Series 未使用指定轴或线宽。");
            Assert(!ReferenceEquals(a.ConfiguredAxes["x2"], b.ConfiguredAxes!["x2"]), "不同实际图表不能共享轴对象。");
            Assert(a.ConfiguredAxes["y3"].TickGenerator.Ticks.Any(t => t.IsMajor && t.Position == 5)
                && a.ConfiguredAxes["y3"].TickGenerator.Ticks.Any(t => !t.IsMajor && t.Position == 1), "自定义主刻度或次刻度未生效。");
            a.Series = [Source(1000)]; PlotLayout(panel);
            Assert(a.ConfiguredAxes["y3"].Min == -20 && a.ConfiguredAxes["y3"].Max == 20, "新测量数据覆盖了手动范围。");
            a.ViewportRequest = new(1, .8); var zoom = a.ConfiguredAxes["y3"].Max;
            a.Surface = System.Windows.Media.Brushes.White; PlotLayout(panel);
            Assert(a.ConfiguredAxes["y3"].Max == zoom, "换主题导致用户视口丢失。");
            Complete(() => store.SaveAsync(PlotTypeTemplates.Create("CUSTOM", "共享自定义", "LIV") with { Series = [PlotTypeTemplates.Create("CUSTOM", "共享自定义", "LIV").Series[0] with { Width = 6 }] }), panel);
            a.UsageKey = b.UsageKey = "LIV"; a.ConfigurationId = b.ConfigurationId = ""; PlotLayout(panel);
            Complete(() => store.SaveUsageBindingsAsync(new Dictionary<string,string> { ["LIV"] = "CUSTOM" }, 0), panel); PlotLayout(panel);
            Assert(a.EffectiveConfigurationId == "CUSTOM" && b.EffectiveConfigurationId == "CUSTOM" && b.PlotControl!.Plot.GetPlottables<Scatter>().Single().LineWidth == 6, "应用关系修改必须通知所有引用此业务类型的图表。");
            Assert(!ReferenceEquals(a.ConfiguredAxes!["y1"], b.ConfiguredAxes!["y1"]), "应用关系不能导致实际图共享轴实例。");
            a.UsageKey = b.UsageKey = "";
            a.ConfigurationId = "missing"; PlotLayout(panel);
            Assert(a.PlotControl is null && a.ErrorText.Contains("missing"), "配置丢失仍显示旧曲线。");
            a.ConfigurationId = ""; PlotLayout(panel);
            Assert(a.PlotControl is not null && a.ConfiguredAxes is null, "旧接口回退残留附加轴。");
            File.WriteAllText(path + "-plot-types", "broken-json");
            a.UseBasicStyleWhenMissingConfiguration = true;
            a.ConfigurationService = new PlotTypeConfigurationService(path + "-plot-types"); a.ConfigurationId = "LIV";
            PlotLayout(panel);
            // The service may complete after the first Dispatcher pass.
            AssertThrows<InvalidDataException>(() => Complete(a.ConfigurationService.InitializeAsync, panel)); PlotLayout(panel);
            Assert(a.PlotControl is null && a.ErrorText.Contains("无法读取"), "基础样式回退不能掩盖配置库损坏。");
        });
    }

    private static void TestCurvilinearView()
    {
        WithPlotFile(path =>
        {
            var page = new CurvilinearViewModel(new AppContext(path));
            var view = new CurvilinearView { DataContext = page };
            using var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            using var host = ThemeHost(view);
            try
            {
                host.RootVisual = view; PlotLayout(view); Complete(() => page.LoadedCommand.ExecuteAsync(null), view); PlotLayout(view);
                Assert(((Border)view.FindName("EmptyState")).IsVisible && page.Types.Count == 0, "未配置时应显示空状态。");
                PlotPreview(view, "curvilinear-empty.png");
                CreatePlotDraft(page, "LIV"); PlotLayout(view);
                page.OpenInspectorCommand.Execute("0"); PlotLayout(view);
                var title = (TextBox)view.FindName("AxisTitleInput"); title.SetCurrentValue(TextBox.TextProperty, "输入绑定验证");
                Assert(page.SelectedAxis!.Title == "输入绑定验证", "轴标题没有更新 ViewModel。");
                page.AddAxisCommand.Execute("X"); page.AddAxisCommand.Execute("Y"); PlotLayout(view);
                var plot = (OperationPlot)view.FindName("PreviewPlot"); Assert(plot.ConfiguredAxes!.Count == 5, "实际 WPF 预览没有绘制新增坐标轴。");
                var table = (ListBox)view.FindName("SeriesList");
                var ySelector = Descendants<ComboBox>(table).First(box => BindingOperations.GetBinding(box, Selector.SelectedValueProperty)?.Path.Path == "YAxisId");
                ySelector.SetCurrentValue(Selector.SelectedValueProperty, page.SelectedAxis!.Id); PlotLayout(view);
                Assert(page.SelectedType!.Series[0].YAxisId == page.SelectedAxis.Id, "Series 表格未绑定选择的 Y 轴。");
                page.SelectedAxis.Title = "新增坐标轴"; page.SelectedAxis.Color = "#E58FA8";
                page.SelectedAxis.AutoRange = false; page.SelectedAxis.Maximum = "150"; page.SelectedAxis.AutomaticTicks = false; page.SelectedAxis.TickInterval = "30";
                PlotLayout(view, 1920, 1080); PlotPreview(view, "curvilinear-wpf-1920.png");
                PlotLayout(view); PlotPreview(view, "curvilinear-wpf-1366.png");
                Assert(plot.ActualWidth > 300 && plot.ActualHeight > 150, "预览面积不足。");
                var drawer = (Grid)view.FindName("InspectorDrawer");
                var plotWidth = plot.ActualWidth;
                Assert(drawer.IsVisible && drawer.TranslatePoint(new Point(), view).X < plot.TranslatePoint(new Point(plot.ActualWidth, 0), view).X, "属性抽屉应覆盖预览，不能占用布局列。");
                page.CloseInspectorCommand.Execute(null); PlotLayout(view);
                Assert(!drawer.IsVisible && plot.ActualWidth == plotWidth, "关闭抽屉不应重新挤压图表布局。");
                PlotPreview(view, "curvilinear-expanded.png");
                page.OpenInspectorCommand.Execute("0"); PlotLayout(view);
                page.InspectorTab = 1; PlotLayout(view); PlotPreview(view, "curvilinear-series.png");
                page.InspectorTab = 2; PlotLayout(view); PlotPreview(view, "curvilinear-chart.png");
                page.OpenColorCommand.Execute("series"); PlotLayout(view); page.CloseDialogsCommand.Execute(null);
                page.NewTypeCommand.Execute(null); page.SelectedTemplate = "SPECTRUM"; PlotLayout(view); PlotPreview(view, "curvilinear-new-type.png"); page.CloseDialogsCommand.Execute(null);
                page.InspectorTab = 0;
                PlotLayout(view,640,450);
                var viewport=(ScrollViewer)view.FindName("EditorViewport");
                Assert(viewport.ScrollableWidth>0&&viewport.ScrollableHeight>0,"小窗口应能滚动访问完整编辑器。");
                var theme = new ThemeService(path + "-theme");
                Complete(() => theme.SetThemeAsync(ThemeMode.Light), view); PlotLayout(view); PlotPreview(view, "curvilinear-wpf-light.png");
                AssertColor(view.Background, "#F4F6FA", "曲线编辑器浅色背景");
                AssertColor(plot.Surface, "#EDF1F7", "ScottPlot 浅色背景");
                Assert(page.SelectedAxis.Title == "新增坐标轴" && page.SelectedType.Series[0].YAxisId == page.SelectedAxis.Id, "切换主题丢失编辑状态。");
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); PlotLayout(view);
                Complete(() => page.SaveCommand.ExecuteAsync(null), view); Assert(!page.SelectedType.IsDirty, "保存按钮命令未提交配置。");
                page.OpenUsageCommand.Execute(null); PlotLayout(view); PlotPreview(view, "curvilinear-usage.png");
                var usage = (Grid)view.FindName("UsageDrawer");
                var selector = Descendants<ComboBox>(usage).First();
                selector.SetCurrentValue(Selector.SelectedValueProperty, ""); PlotLayout(view);
                Assert(page.UsageBindings[0].ConfigId == "", "应用关系下拉框未更新草稿。");
                page.CloseUsageCommand.Execute(null);
                page.NewTypeCommand.Execute(null); PlotLayout(view);
                var templateSelector = Descendants<ComboBox>(view).Single(box =>
                    BindingOperations.GetBinding(box, Selector.SelectedValueProperty)?.Path.Path == "SelectedTemplate");
                templateSelector.SetCurrentValue(Selector.SelectedValueProperty, "IRVR"); PlotLayout(view);
                Assert(page.SelectedTemplate == "IRVR" && page.TypeId == "IRVR" && page.TypeName == "IRVR 特性曲线", "创建方式选择 IRVR 后未填写类型信息。");
                PlotPreview(view, "curvilinear-irvr-template.png");
                page.CloseDialogsCommand.Execute(null);
                Assert(page.Types.All(t => t.ConfigId != "IRVR") && page.Store.Find("IRVR") is null, "取消 IRVR 模板不应创建配置。");
                CreatePlotDraft(page, "IRVR"); PlotLayout(view);
                Assert(page.SelectedType!.Series.Single().SourceKey == "reverseCurrent" && plot.ConfiguredAxes!.Count == 2
                    && plot.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 1, "IRVR 模板未创建有效的轴、数据键和实际预览曲线。");
                Complete(() => page.SaveCommand.ExecuteAsync(null), view);
                page.OpenUsageCommand.Execute(null);
                page.UsageBindings.Single(u => u.Key == "IRVR").ConfigId = "IRVR";
                Complete(() => page.SaveUsageCommand.ExecuteAsync(null), view);
                Assert(page.Store.ResolveUsage("IRVR") == "IRVR" && page.UsageError.Length == 0, "新建 IRVR 模板无法应用到实际 IRVR 业务图。");
                Assert(errors.Messages.Count == 0, "曲线页绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }

    private static void TestCurvilinearNavigation()
    {
        WithPlotFile(path =>
        {
            var context = new AppContext(path); context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context); bootstrapper.Run(); var manager = bootstrapper.Manager;
            var root = new ContentControl();
            root.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/BarChip.Language;component/Languages/zh-CN.xaml", UriKind.Relative) });
            RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = new HwndSource(new HwndSourceParameters("CommonParameterNavigation") { Width = 1920, Height = 1080, PositionX = -32000, PositionY = -32000, WindowStyle = unchecked((int)0x80000000) });
            host.RootVisual = root; PlotLayout(root); Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); PlotLayout(root);
            var settingView = (TestSettingView)ActiveView(manager, RegionConstant.MainRegion); var setting = (TestSettingViewModel)settingView.DataContext;
            var common = (CommonParamView)ActiveView(manager, RegionConstant.TestSettingContentRegion);
            var view = (CurvilinearView)ActiveView(manager, RegionConstant.CommonParameterRegion); var page = (CurvilinearViewModel)view.DataContext;
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root); PlotLayout(root);
            Assert(context.Condition!.StationConditions.Count == 0 && ((CommonParamViewModel)common.DataContext).CurrentPage!.Title == "曲线坐标", "公共曲线配置不应依赖工位。");
            Assert(page.Types.Count == 0, "公共参数导航不能隐式创建曲线配置。");
            PlotPreview(root, "curvilinear-common-empty.png");
            CreatePlotDraft(page, "LIV"); PlotLayout(root);
            PlotLayout(root, 1920, 1080); PlotPreview(root, "curvilinear-common-1920.png");
            PlotLayout(root); PlotPreview(root, "curvilinear-common-1366.png");
            page.OpenInspectorCommand.Execute("0"); PlotLayout(root); PlotPreview(root, "curvilinear-common-drawer.png");
            page.SelectedAxis!.Title = "跨导航草稿";
            foreach (var button in Descendants<Button>(view).Where(b => b.IsVisible))
            {
                var pos = button.TranslatePoint(new Point(), root);
                Assert(pos.X >= 0 && pos.X + button.ActualWidth <= root.ActualWidth + 1, "公共参数中按钮超出窗口。");
            }
            page.OpenColorCommand.Execute("axis");PlotLayout(root);
            setting.AddStation(new StationInfoBase { Description = "测试工位" }); PlotLayout(root);
            Assert(!page.IsColorOpen,"离开公共参数后颜色浮层没有关闭。");
            var station = (ConditionBaseViewModel)((ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
            Assert(station.Items.All(i => i.NavigateView != nameof(CurvilinearView)), "工位页签仍然包含曲线配置。");
            setting.NavigateConditionRegionCommand.Execute(nameof(CommonParamView)); PlotLayout(root);
            Assert(ReferenceEquals(view, ActiveView(manager, RegionConstant.CommonParameterRegion)) && page.SelectedAxis.Title == "跨导航草稿", "公共子导航未复用视图或丢失草稿。");
        });
    }

    private static void TestCurvilinearHomepage()
    {
        WithPlotFile(path =>
        {
            var context = new AppContext(path) { Condition = OperationConfiguration(1, 1) };
            context.Condition.StationConditions[0].FlowConfiguration = new()
            {
                Nodes = [new() { ActionId = "builtin.liv", Name = "LIV 扫描" }]
            };
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var view = new OperationView { DataContext = page };
            using var host = ThemeHost(view);
            using var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            try
            {
                Complete(() => page.LoadedCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                var chart = page.Stations[0].Charts.Single(c => c.Key.StartsWith("spectrum:"));
                chart.Series = [new OperationCurveSeries("测量数据", [850, 851, 852], [-60, -15, -55]) { SourceKey = "intensity" }];
                PlotLayout(view, 1920, 1080);
                var actual = Descendants<OperationPlot>(view).Single(p => p.IsVisible && p.PlotControl is not null);
                Assert(actual.UsageKey == "SPECTRUM" && ReferenceEquals(actual.ConfigurationService, context.PlotTypes), "首页实际曲线未接入应用公共类型库。");
                Assert(context.PlotTypes.GetAll().Count == 0 && actual.ConfiguredAxes is null && actual.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 1, "没有配置时首页必须仍以基础样式绘制测量数据。");
                var editor = new CurvilinearViewModel(context); Complete(() => editor.LoadedCommand.ExecuteAsync(null), view);
                CreatePlotDraft(editor, "SPECTRUM");
                editor.SelectedType.Title = "光谱配置同步验证";
                editor.SelectedType.ShowTitle = true;
                editor.SelectedType.Axes[0].Title = "更新波长 (nm)";
                editor.SelectedType.Series[0].Width = "4";
                editor.SelectedType.Series[0].Color = "#E58FA8";
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                var line = actual.PlotControl!.Plot.GetPlottables<Scatter>().Single();
                Assert(line.LineWidth == 4 && ((ScottPlot.AxisPanels.AxisBase)actual.ConfiguredAxes!["x1"]).LabelText == "更新波长 (nm)", "编辑器保存后首页实际曲线没有更新。");
                Assert(actual.PlotControl.Plot.Axes.Title.Label.Text.Contains("光谱配置同步验证"), "图表标题没有应用到实际曲线。");
                PlotPreview(view, "curvilinear-homepage-applied.png");
                chart.PlotConfigId = "EA"; PlotLayout(view, 1920, 1080);
                Assert(actual.ConfiguredAxes is null && actual.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 1, "切换到未配置类型应清理已配置的轴并使用基础样式。");
                CreatePlotDraft(editor, "EA"); Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                Assert(actual.ErrorText.Contains("curve1") && !actual.PlotControl!.Plot.GetPlottables<Scatter>().Any(), "不匹配的数据键不应显示为其它 Series。");
                var run = new OperationRunData(Guid.NewGuid(), Guid.NewGuid(), "LIV 测试", 1, 1, []);
                run.BeginChip(1); run.RecordLiv([0, 20, 40], [0, 8, 25], [0, 1.2, 1.8]);
                chart.PlotConfigId = "";
                var livChart = page.Stations[0].Charts.Single(c => c.Key == "liv");
                Assert(livChart.PlotUsageKey == "LIV", "实际 LIV 图必须使用 LIV 应用关系。");
                livChart.Series = run.Capture().Curves["liv"];
                PlotLayout(view, 1920, 1080);
                actual = Descendants<OperationPlot>(view).Single(p => p.IsVisible && ReferenceEquals(p.DataContext, livChart));
                Assert(actual.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 2 && actual.ConfiguredAxes is null, "未配置 LIV 时两条测量曲线也应显示。");
                CreatePlotDraft(editor, "LIV");
                editor.SelectedType!.Name = "自定义 LIV 显示名";
                editor.AddAxisCommand.Execute("X"); var currentAxis = editor.SelectedAxis!;
                editor.AddAxisCommand.Execute("Y"); var powerAxis = editor.SelectedAxis!;
                powerAxis.AutoRange = false; powerAxis.Minimum = "0"; powerAxis.Maximum = "60";
                editor.SelectedType.Series[0].XAxisId = currentAxis.Id; editor.SelectedType.Series[0].YAxisId = powerAxis.Id;
                editor.SelectedType.Series[0].Width = "5";
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                var livLines = actual.PlotControl!.Plot.GetPlottables<Scatter>().ToArray();
                Assert(livLines.Length == 2 && livLines[0].LineWidth == 5 && ReferenceEquals(livLines[0].Axes.XAxis, actual.ConfiguredAxes![currentAxis.Id]) && ReferenceEquals(livLines[0].Axes.YAxis, actual.ConfiguredAxes[powerAxis.Id]) && ReferenceEquals(livLines[1].Axes.YAxis, actual.ConfiguredAxes["y2"]), "LIV 应按配置 ID 和 power/voltage 数据键匹配，各自绑定所选轴，不依赖显示名称。");
                Assert(actual.ConfiguredAxes![powerAxis.Id].Max == 60 && actual.ErrorText.Length == 0, "首页 LIV 未应用配置范围或保留了缺失配置提示。");
                PlotPreview(view, "curvilinear-liv-applied.png");
                editor.NewTypeCommand.Execute(null); editor.TypeId = "MY_LIV"; editor.TypeName = "自定义显示配置"; editor.ConfirmTypeCommand.Execute(null);
                editor.AddAxisCommand.Execute("X"); editor.AddAxisCommand.Execute("Y"); editor.AddSeriesCommand.Execute(null);
                editor.SelectedSeries!.SourceKey = "power"; editor.SelectedSeries.Name = "自定义光功率"; editor.SelectedSeries.Width = "6";
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                Assert(actual.EffectiveConfigurationId == "LIV", "新建独立配置不能提前改变实际图的应用关系。");
                editor.OpenUsageCommand.Execute(null); editor.UsageBindings.Single(u => u.Key == "LIV").ConfigId = "MY_LIV";
                editor.CloseUsageCommand.Execute(null); PlotLayout(view, 1920, 1080);
                Assert(actual.EffectiveConfigurationId == "LIV", "取消应用设置不应改变首页。");
                editor.OpenUsageCommand.Execute(null); editor.UsageBindings.Single(u => u.Key == "LIV").ConfigId = "MY_LIV";
                Complete(() => editor.SaveUsageCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                Assert(editor.UsageError.Length == 0 && actual.EffectiveConfigurationId == "MY_LIV" && actual.PlotControl!.Plot.GetPlottables<Scatter>().Single().LineWidth == 6, "自定义空白配置保存应用关系后未更新实际 LIV。");
                livChart.Series = run.Capture().Curves["liv"].Select(s => s with { SourceKey = null }).ToArray(); PlotLayout(view, 1920, 1080);
                Assert(actual.PlotControl!.Plot.GetPlottables<Scatter>().Single().LineWidth == 6 && actual.ErrorText.Length == 0, "历史 LIV 标准名称应按业务类型兼容自定义显示配置。");
                var copy = livChart.Copy();
                Assert(copy.PlotUsageKey == "LIV" && copy.PlotConfigId == "", "复制图表必须保留业务应用键。");
                PlotPreview(view, "curvilinear-custom-applied.png");
                page.DetailTab = 1; PlotLayout(view, 1920, 1080);
                Assert(page.Charts.Single(c => c.Key == "liv").PlotUsageKey == "LIV", "历史页重建图表丢失应用键。");
                page.PinStationCommand.Execute(page.Stations[0]); page.ComparisonKind = "LIV"; page.DetailTab = 2; PlotLayout(view, 1920, 1080);
                var comparison = Descendants<OperationPlot>(view).Single(p => p.IsVisible && p.PlotControl is not null);
                Assert(comparison.UsageKey == "LIV" && comparison.EffectiveConfigurationId == "MY_LIV" && comparison.PlotControl!.Plot.GetPlottables<Scatter>().Single().LineWidth == 6, "对比页未使用当前公共应用关系。");
                Assert(errors.Messages.Count == 0, "首页类型配置绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }

    private static void TestCurvilinearUsageBindings()
    {
        WithPlotFile(path =>
        {
            var store = new PlotTypeConfigurationService(path + "-plot-types"); var root = new Border();
            Complete(() => store.SaveAsync(PlotTypeTemplates.Create("CUSTOM", "自定义 LIV", "LIV")), root);
            Complete(() => store.SaveAsync(PlotTypeTemplates.Create("SPECTRUM", "光谱", "SPECTRUM")), root);
            var updates = 0; store.Changed += (_, e) => { if(e.BindingsChanged) updates++; };
            var binding = new Dictionary<string,string> { ["LIV"] = "CUSTOM", ["SPECTRUM"] = "" };
            Complete(() => store.SaveUsageBindingsAsync(binding, 0), root);
            Assert(store.ResolveUsage("LIV") == "CUSTOM" && store.ResolveUsage("SPECTRUM") == "" && updates == 1, "应用关系未提交或基础样式选择无效。");
            binding["LIV"] = "SPECTRUM";
            Assert(store.ResolveUsage("LIV") == "CUSTOM", "调用方修改字典污染生效关系。");
            AssertThrows<ArgumentException>(() => Complete(() => store.SaveUsageBindingsAsync(binding, 1), root));
            binding["LIV"] = "missing";
            AssertThrows<ArgumentException>(() => Complete(() => store.SaveUsageBindingsAsync(binding, 1), root));
            binding["LIV"] = "CUSTOM";
            AssertThrows<InvalidOperationException>(() => Complete(() => store.SaveUsageBindingsAsync(binding, 0), root));
            using (var locked = new FileStream(path + "-plot-types", FileMode.Open, FileAccess.Read, FileShare.Read))
                AssertThrows<IOException>(() => Complete(() => store.SaveUsageBindingsAsync(new Dictionary<string,string> { ["LIV"] = "" }, 1), root));
            Assert(store.BindingsRevision == 1 && updates == 1 && store.ResolveUsage("LIV") == "CUSTOM", "保存失败改变了应用关系。");
            Complete(() => store.SaveAsync(store.Find("CUSTOM")! with { Name = "保存参数后保留关系" }), root);
            var restored = new PlotTypeConfigurationService(path + "-plot-types"); Complete(restored.InitializeAsync, root);
            Assert(restored.ResolveUsage("LIV") == "CUSTOM" && restored.ResolveUsage("SPECTRUM") == "" && restored.BindingsRevision == 1, "重启或保存类型丢失应用关系。");
            AssertThrows<ArgumentException>(() => Complete(() => store.SaveAsync(store.Find("CUSTOM")! with { Series = [] }), root));
            Assert(store.Find("CUSTOM")!.Series.Length == 2, "无效类型修改破坏已应用的显示配置。");
        });
    }
}
