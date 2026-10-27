using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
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
            foreach (var suffix in new[] { "-plot-types", "-plot-types.tmp", "-plot-types-stations.json", "-theme" }) File.Delete(path + suffix);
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
            var draft = PlotTestFixtures.Create("LIV", "LIV 特性曲线", "LIV");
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
        page.TypeName = template;
        page.ConfirmTypeCommand.Execute(null);
        var selected = page.SelectedType!;
        if (template == "EMPTY") return;
        var fixture = PlotTestFixtures.Create(selected.ConfigId, template, template);
        foreach (var axis in fixture.Axes) selected.Axes.Add(new PlotAxisEditor(axis));
        foreach (var series in fixture.Series) selected.Series.Add(new PlotSeriesEditor(series));
        page.SelectedAxis = selected.Axes.FirstOrDefault();
        page.SelectedSeries = selected.Series.FirstOrDefault();
    }

    private static void TestCurvilinearDrafts()
    {
        WithPlotFile(path =>
        {
            var page = CreateCurveEditor(new AppContext(path)); var root = new Border();
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            Assert(page.Types.Count == 0 && page.SelectedType is null && page.PreviewSeries.Count == 0, "首次进入编辑器必须为空。");
            page.NewTypeCommand.Execute(null); page.CloseDialogsCommand.Execute(null);
            Assert(page.Types.Count == 0, "取消空白类型创建不应创建配置。");
            page.NewTypeCommand.Execute(null); page.TypeName = "空白类型"; page.ConfirmTypeCommand.Execute(null);
            Assert(page.SelectedType!.Axes.Count == 0 && page.SelectedType.Series.Count == 0, "空白配置不应自动填充坐标轴或 Series。");
            Assert(page.SelectedType.ConfigId.StartsWith("plot-", StringComparison.Ordinal) && page.SelectedType.ConfigId.Length == 37, "新类型应由系统生成隐藏且稳定的 ConfigId。");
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
            page.SelectedAxis = first;
            page.DeleteAxisCommand.Execute(y3);
            Assert(page.IsDeleteAxisOpen && page.SelectedAxis == y3, "删除未选中的轴必须针对该行迁移绑定。");
            page.ReplacementAxis = liv.YAxes.First(); page.ConfirmDeleteAxisCommand.Execute(null);
            Assert(!liv.Axes.Contains(y3) && liv.Series[0].YAxisId == page.ReplacementAxis.Id, "迁移或删除坐标轴失败。");
            var sourceSeries = liv.Series[1];
            page.SelectedSeries = liv.Series[0];
            page.CopySeriesCommand.Execute(sourceSeries); var copy = page.SelectedSeries!;
            Assert(liv.Series.Count == 3 && copy.SourceKey == sourceSeries.SourceKey && copy.Id != sourceSeries.Id,
                "复制未选中的 Series 应复制该行数据键并生成独立身份。");
            page.SelectedSeries = liv.Series[0]; page.DeleteSeriesCommand.Execute(copy);
            Assert(liv.Series.Count == 2 && liv.Series.Contains(sourceSeries) && page.SelectedSeries == liv.Series[0],
                "删除未选中的 Series 不应误删或切换当前项。");
            Assert(!page.DeleteSeriesCommand.CanExecute(copy), "已删除的行不应继续允许操作。");
            Complete(() => page.SaveCommand.ExecuteAsync(null), root);
            Assert(!liv.IsDirty && page.Store.Find(liv.ConfigId)!.Axes.Length == 4, "配置保存失败。");
            page.CopyTypeCommand.Execute(null); page.TypeName = "复用测试"; page.ConfirmTypeCommand.Execute(null);
            Assert(page.SelectedType!.ConfigId != liv.ConfigId && page.SelectedType.IsDirty, "复制类型应生成新的内部 ID。");
            page.SelectedType.Axes[0].Title = "副本标题";
            Assert(liv.Axes[0].Title != "副本标题", "复制类型仍共享可变轴编辑器。");
            page.ConfirmDiscardCommand.Execute(null);
            Assert(page.SelectedType == liv && page.Types.Count == 2, "撤销新草稿未移除类型。");
        });
    }

    private static void TestCurvilinearRendering()
    {
        WithPlotFile(path =>
        {
            var store = TestPlotStore(new AppContext(path));
            var panel = new StackPanel();
            Complete(() => store.SaveAsync(PlotTestFixtures.Create("LIV", "LIV 特性曲线", "LIV")), panel);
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
            var custom = PlotTestFixtures.Create("CUSTOM", "共享自定义", "LIV") with { Series = [PlotTestFixtures.Create("CUSTOM", "共享自定义", "LIV").Series[0] with { Width = 6 }] };
            Complete(() => store.SaveAsync(custom), panel); PlotLayout(panel);
            a.ConfigurationId = b.ConfigurationId = "CUSTOM"; PlotLayout(panel);
            Assert(a.EffectiveConfigurationId == "CUSTOM" && b.EffectiveConfigurationId == "CUSTOM" && b.PlotControl!.Plot.GetPlottables<Scatter>().Single().LineWidth == 6, "按 ConfigId 的类型更新没有通知实际图表。");
            Assert(!ReferenceEquals(a.ConfiguredAxes!["y1"], b.ConfiguredAxes!["y1"]), "应用关系不能导致实际图共享轴实例。");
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
            var page = CreateCurveEditor(new AppContext(path));
            var view = new CurvilinearView { DataContext = page };
            using var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            using var host = ThemeHost(view);
            try
            {
                host.RootVisual = view; PlotLayout(view); Complete(() => page.LoadedCommand.ExecuteAsync(null), view); PlotLayout(view);
                Assert(((Border)view.FindName("EmptyState")).IsVisible && page.Types.Count == 0, "未配置时应显示空状态。");
                PlotPreview(view, "curvilinear-empty.png");
                CreatePlotDraft(page, "LIV"); PlotLayout(view);
                foreach (var name in new[] { "NewTypeButton", "CopyTypeButton", "ImportTypesButton", "ExportTypesButton", "SaveTypeButton" })
                    Assert(((Button)view.FindName(name)).IsVisible, "必要的曲线操作不可见：" + name);
                foreach (var name in new[] { "WorkspaceToolbar", "TypesPanel", "AxesPanel", "ChartPanel", "SeriesPanel" })
                    AssertColor(((Border)view.FindName(name)).Background, "#222222", "工作区面板底色应统一");
                page.OpenInspectorCommand.Execute("0"); PlotLayout(view);
                var title = (TextBox)view.FindName("AxisTitleInput"); title.SetCurrentValue(TextBox.TextProperty, "输入绑定验证");
                Assert(page.SelectedAxis!.Title == "输入绑定验证", "轴标题没有更新 ViewModel。");
                page.AddAxisCommand.Execute("X"); page.AddAxisCommand.Execute("Y"); PlotLayout(view);
                var plot = (OperationPlot)view.FindName("PreviewPlot"); Assert(plot.ConfiguredAxes!.Count == 5, "实际 WPF 预览没有绘制新增坐标轴。");
                var table = (ListBox)view.FindName("SeriesList");
                var selectedSeries = page.SelectedSeries!;
                var rowSource = page.SelectedType!.Series.Last();
                var copyButton = Descendants<Button>(table).Single(button => button.Command == page.CopySeriesCommand && button.DataContext == rowSource);
                Assert(copyButton.IsVisible && AutomationProperties.GetName(copyButton).Contains(rowSource.Name), "行内复制按钮应可见且说明操作对象。");
                ((IInvokeProvider)new ButtonAutomationPeer(copyButton)).Invoke(); PlotLayout(view);
                var rowCopy = page.SelectedSeries!;
                Assert(rowCopy != rowSource && rowCopy.SourceKey == rowSource.SourceKey && page.SelectedType.Series.Count == 3,
                    "实际行内按钮复制了选中行而非所在行。");
                page.SelectedSeries = selectedSeries; PlotLayout(view);
                var deleteButton = Descendants<Button>(table).Single(button => button.Command == page.DeleteSeriesCommand && button.DataContext == rowCopy);
                ((IInvokeProvider)new ButtonAutomationPeer(deleteButton)).Invoke(); PlotLayout(view);
                Assert(!page.SelectedType.Series.Contains(rowCopy) && page.SelectedType.Series.Count == 2 && page.SelectedSeries == selectedSeries,
                    "实际行内删除按钮误删或切换了选中行。");
                ((IInvokeProvider)new ButtonAutomationPeer(copyButton)).Invoke(); PlotLayout(view);
                var selectedCopy = page.SelectedSeries!;
                var selectedDelete = Descendants<Button>(table).Single(button => button.Command == page.DeleteSeriesCommand && button.DataContext == selectedCopy);
                ((IInvokeProvider)new ButtonAutomationPeer(selectedDelete)).Invoke(); PlotLayout(view);
                Assert(!page.SelectedType.Series.Contains(selectedCopy) && page.SelectedSeries == selectedSeries,
                    "删除选中行后应选择剩余行，不能因列表的双向绑定清空属性面板。");
                var selectedAxis = page.SelectedAxis!;
                page.AddAxisCommand.Execute("X"); var unusedAxis = page.SelectedAxis!;
                page.SelectedAxis = selectedAxis; PlotLayout(view);
                var axesPanel = (Border)view.FindName("AxesPanel");
                var axisDelete = Descendants<Button>(axesPanel).Single(button => button.Command == page.DeleteAxisCommand && button.DataContext == unusedAxis);
                ((IInvokeProvider)new ButtonAutomationPeer(axisDelete)).Invoke(); PlotLayout(view);
                Assert(!page.SelectedType.Axes.Contains(unusedAxis) && page.SelectedAxis == selectedAxis && !page.IsDeleteAxisOpen,
                    "未引用轴的行内删除不应删除选中轴或打开迁移弹窗。");
                page.InspectorTab = 0; PlotLayout(view);
                var ySelector = Descendants<ComboBox>(table).First(box => BindingOperations.GetBinding(box, Selector.SelectedValueProperty)?.Path.Path == "YAxisId");
                ySelector.SetCurrentValue(Selector.SelectedValueProperty, page.SelectedAxis!.Id); PlotLayout(view);
                Assert(page.SelectedType!.Series[0].YAxisId == page.SelectedAxis.Id, "Series 表格未绑定选择的 Y 轴。");
                page.SelectedAxis.Title = "新增坐标轴"; page.SelectedAxis.Color = "#E58FA8";
                page.SelectedAxis.AutoRange = false; page.SelectedAxis.Maximum = "150"; page.SelectedAxis.AutomaticTicks = false; page.SelectedAxis.TickInterval = "30";
                var titleDisplay = Descendants<ComboBox>(view).Single(box => BindingOperations.GetBinding(box, Selector.SelectedValueProperty)?.Path.Path == "TitleDisplay");
                titleDisplay.SetCurrentValue(Selector.SelectedValueProperty, PlotAxisTitleDisplay.HorizontalAbove); PlotLayout(view);
                Assert(page.SelectedAxis.TitleDisplay == PlotAxisTitleDisplay.HorizontalAbove && plot.HorizontalTitles.Count == 1, "标题显示选项未更新实际预览。");
                page.SelectedAxis = page.SelectedType.XAxes.First(); PlotLayout(view);
                Assert(!titleDisplay.IsVisible, "X 轴不应显示 Y 轴标题布局选项。");
                page.SelectedAxis = page.SelectedType.YAxes.Last(); PlotLayout(view);
                PlotLayout(view, 1920, 1080); PlotPreview(view, "curvilinear-wpf-1920.png");
                PlotLayout(view); PlotPreview(view, "curvilinear-wpf-1366.png");
                Assert(plot.ActualWidth > 280 && plot.ActualHeight > 150, "预览面积不足。");
                var drawer = (Grid)view.FindName("InspectorDrawer");
                var plotWidth = plot.ActualWidth;
                Assert(drawer.IsVisible && drawer.TranslatePoint(new Point(), view).X >= plot.TranslatePoint(new Point(plot.ActualWidth, 0), view).X, "宽屏属性抽屉应为预览让出版面。");
                page.CloseInspectorCommand.Execute(null); PlotLayout(view);
                Assert(!drawer.IsVisible && plot.ActualWidth > plotWidth, "关闭抽屉应恢复预览宽度。");
                PlotPreview(view, "curvilinear-expanded.png");
                page.OpenInspectorCommand.Execute("0"); PlotLayout(view);
                page.InspectorTab = 1; PlotLayout(view);
                var drawerXAxis = (ComboBox)view.FindName("SeriesXAxisSelector");
                var drawerYAxis = (ComboBox)view.FindName("SeriesYAxisSelector");
                var originalXAxis = page.SelectedSeries!.XAxisId;
                var originalYAxis = page.SelectedSeries.YAxisId;
                drawerXAxis.SetCurrentValue(Selector.SelectedValueProperty, page.SelectedType.XAxes.Last().Id);
                drawerYAxis.SetCurrentValue(Selector.SelectedValueProperty, page.SelectedType.YAxes.First().Id); PlotLayout(view);
                Assert(page.SelectedSeries.XAxisId == page.SelectedType.XAxes.Last().Id
                    && page.SelectedSeries.YAxisId == page.SelectedType.YAxes.First().Id
                    && Equals(ySelector.SelectedValue, page.SelectedSeries.YAxisId), "Series 抽屉与表格的轴绑定没有同步。");
                drawerXAxis.SetCurrentValue(Selector.SelectedValueProperty, originalXAxis);
                drawerYAxis.SetCurrentValue(Selector.SelectedValueProperty, originalYAxis); PlotLayout(view);
                Assert(Descendants<Border>(drawer).Any(b => b.Effect is System.Windows.Media.Effects.DropShadowEffect && b.BorderThickness == new Thickness(0)), "属性抽屉应使用阴影而非边框分隔。");
                PlotPreview(view, "curvilinear-series.png");
                page.InspectorTab = 2; PlotLayout(view); PlotPreview(view, "curvilinear-chart.png");
                var typeName = (TextBox)view.FindName("TypeNameInput");
                typeName.SetCurrentValue(TextBox.TextProperty, "重命名后的曲线类型"); PlotLayout(view);
                Assert(page.SelectedType.Name == "重命名后的曲线类型" && page.SelectedType.IsDirty, "属性中的类型名称未更新当前草稿。");
                page.OpenColorCommand.Execute("series"); PlotLayout(view); page.CloseDialogsCommand.Execute(null);
                page.NewTypeCommand.Execute(null); PlotLayout(view); PlotPreview(view, "curvilinear-new-type.png");
                Assert(Descendants<TextBox>(view).Where(input => input.IsVisible).All(input =>
                    BindingOperations.GetBinding(input, TextBox.TextProperty)?.Path.Path is not ("TypeId" or "ConfigId")), "新建对话框仍显示内部 ID 输入。");
                Assert(!Descendants<ComboBox>(view).Any(box => box.IsVisible && BindingOperations.GetBinding(box, Selector.SelectedItemProperty)?.Path.Path == "SelectedTemplate"), "新建对话框仍有模板选项。");
                page.CloseDialogsCommand.Execute(null);
                page.InspectorTab = 0;
                PlotLayout(view,640,450);
                var viewport=(ScrollViewer)view.FindName("EditorViewport");
                Assert(viewport.ScrollableWidth>0&&viewport.ScrollableHeight>0,"小窗口应能滚动访问完整编辑器。");
                var theme = new ThemeService(path + "-theme");
                Complete(() => theme.SetThemeAsync(ThemeMode.Light), view); PlotLayout(view); PlotPreview(view, "curvilinear-wpf-light.png");
                AssertColor(view.Background, "#F5F6F8", "曲线编辑器沿用外层页面背景");
                AssertColor(plot.Surface, "#FFFFFF", "ScottPlot 浅色背景");
                foreach (var name in new[] { "WorkspaceToolbar", "TypesPanel", "AxesPanel", "ChartPanel", "SeriesPanel" })
                    AssertColor(((Border)view.FindName(name)).Background, "#FFFFFF", "浅色工作区面板底色应统一");
                Assert(page.SelectedAxis.Title == "新增坐标轴" && page.SelectedType.Series[0].YAxisId == page.SelectedAxis.Id, "切换主题丢失编辑状态。");
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); PlotLayout(view);
                Complete(() => page.SaveCommand.ExecuteAsync(null), view); Assert(!page.SelectedType.IsDirty, "保存按钮命令未提交配置。");
                page.OpenInspectorCommand.Execute("3"); PlotLayout(view); PlotPreview(view, "curvilinear-sources.png");
                page.PickActionsCommand.Execute(null); PlotLayout(view);
                var picker = (Grid)view.FindName("ActionPickerDialog");
                var sourceToggle = Descendants<CheckBox>(picker).Single(c => (c.DataContext as PlotActionChoice)?.Id == "builtin.liv");
                sourceToggle.SetCurrentValue(ToggleButton.IsCheckedProperty, true); PlotLayout(view);
                Assert(page.SelectedType.ActionIds.SequenceEqual(new[] { "builtin.liv" }) && page.SelectedType.IsDirty, "来源选择器未更新关联草稿。");
                PlotPreview(view, "curvilinear-action-picker.png");
                page.CloseActionPickerCommand.Execute(null);
                Complete(() => page.SaveCommand.ExecuteAsync(null), view);
                page.NewTypeCommand.Execute(null); PlotLayout(view);
                CreatePlotDraft(page, "IRVR"); PlotLayout(view);
                Assert(page.SelectedType!.Series.Single().SourceKey == "reverseCurrent" && plot.ConfiguredAxes!.Count == 2
                    && plot.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 1, "IRVR 模板未创建有效的轴、数据键和实际预览曲线。");
                Complete(() => page.SaveCommand.ExecuteAsync(null), view);
                page.PickActionsCommand.Execute(null);
                page.ActionChoices.Single(c => c.Id == "builtin.irvr").IsAssociated = true;
                page.CloseActionPickerCommand.Execute(null);
                Complete(() => page.SaveCommand.ExecuteAsync(null), view);
                Assert(page.Store.FindForAction("builtin.irvr")?.ConfigId == page.SelectedType.ConfigId && page.ErrorMessage.Length == 0, "IRVR 图表 Key 未保存关联。");
                Assert(errors.Messages.Count == 0, "曲线页绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }

    private static void TestCurvilinearNavigation()
    {
        BarChip.Language.LangService.Instance.SwitchLang("zh-CN");
        WithPlotFile(path =>
        {
            var context = new AppContext(path); context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context); bootstrapper.Run(); var manager = bootstrapper.Manager;
            var theme = new ThemeService(path + "-theme");
            var homeModel = ThemeHome(theme);
            var home = new HomePageView { DataContext = homeModel };
            var root = (FrameworkElement)home.Content;
            home.Content = null; root.Resources = home.Resources; root.DataContext = homeModel;
            root.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/BarChip.Language;component/Languages/zh-CN.xaml", UriKind.Relative) });
            RegionManager.SetRegionManager(root, manager);
            using var host = ThemeHost(root);
            Complete(() => homeModel.LoadedCommand.ExecuteAsync(null), root);
            homeModel.CurrentMenu = homeModel.MenuInfos!.Single(menu => menu.ViewName == nameof(TestSettingView));
            host.RootVisual = root; PlotLayout(root); Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); PlotLayout(root);
            var settingView = (TestSettingView)ActiveView(manager, RegionConstant.MainRegion); var setting = (TestSettingViewModel)settingView.DataContext;
            var common = (CommonParamView)ActiveView(manager, RegionConstant.TestSettingContentRegion);
            var commonPage = (CommonParamViewModel)common.DataContext;
            Assert(commonPage.Items.All(i => i.NavigateView != nameof(CurvilinearView)), "公共参数仍包含曲线坐标。");
            var firstStation = setting.AddStation(new StationInfoBase { Description = "曲线工位 A" }); PlotLayout(root);
            var stationPage = (ConditionBaseViewModel)((ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
            var tabs = stationPage.Items.Select(i => i.NavigateView).ToArray();
            Assert(Array.IndexOf(tabs, nameof(CurvilinearView)) == Array.IndexOf(tabs, nameof(ClassificationView)) + 1
                && Array.IndexOf(tabs, nameof(FlowConfigurationView)) == Array.IndexOf(tabs, nameof(CurvilinearView)) + 1, "曲线页签位置错误。");
            stationPage.CurrentPage = stationPage.Items.Single(i => i.NavigateView == nameof(CurvilinearView)); PlotLayout(root);
            var view = (CurvilinearView)ActiveView(manager, RegionConstant.ConditionRegion); var page = (CurvilinearViewModel)view.DataContext;
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root); PlotLayout(root);
            Assert(page.Station?.Id == firstStation.Id, "曲线页未绑定当前工位。");
            Assert(((Button)settingView.FindName("SaveParametersButton")).IsVisible, "工位曲线页缺少统一保存入口。");
            Assert(page.Types.Count == 0, "工位导航不能隐式创建曲线配置。");
            PlotPreview(root, "curvilinear-station-empty.png");
            CreatePlotDraft(page, "LIV"); PlotLayout(root);
            page.SelectedType!.YAxes.First().TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove;
            page.SelectedType.YAxes.Last().TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove;
            page.SelectedType.YAxes.Last().Position = PlotAxisPosition.Left;
            page.AddAxisCommand.Execute("Y"); page.SelectedAxis!.Title = "背光 (mW)";
            page.SelectedAxis.TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove;
            page.CloseInspectorCommand.Execute(null); PlotLayout(root);
            void AssertWorkspaceAlignment()
            {
                var stationPanel = (Border)settingView.FindName("StationPanel");
                var bottom = stationPanel.TranslatePoint(new Point(0, stationPanel.ActualHeight), root).Y;
                foreach (var name in new[] { "TypesPanel", "AxesPanel", "SeriesPanel" })
                {
                    var panel = (Border)view.FindName(name);
                    var panelBottom = panel.TranslatePoint(new Point(0, panel.ActualHeight), root).Y;
                    Assert(Math.Abs(panelBottom - bottom) <= 1, $"{name} 底部未与工位栏对齐：{panelBottom} / {bottom}。");
                }
                var chartPanel = (Border)view.FindName("ChartPanel");
                var preview = (OperationPlot)view.FindName("PreviewPlot");
                Assert(Equals(preview.Surface, chartPanel.Background), "图表与所属面板底色不同，产生了嵌套色圈。");
            }
            PlotLayout(root, 1920, 1080); AssertWorkspaceAlignment(); PlotPreview(root, "curvilinear-station-1920.png");
            PlotLayout(root); AssertWorkspaceAlignment(); PlotPreview(root, "curvilinear-station-1366.png");
            page.OpenInspectorCommand.Execute("0"); PlotLayout(root); PlotPreview(root, "curvilinear-station-drawer.png");
            Complete(() => theme.SetThemeAsync(ThemeMode.Light), root); PlotLayout(root);
            AssertColor(view.Background, "#F5F6F8", "嵌入工位参数页的浅色背景");
            page.CloseInspectorCommand.Execute(null); PlotLayout(root); AssertWorkspaceAlignment(); PlotPreview(root, "curvilinear-station-light.png");
            PlotLayout(root, 1920, 1080); AssertWorkspaceAlignment(); PlotPreview(root, "curvilinear-station-light-1920.png");
            page.OpenInspectorCommand.Execute("0"); PlotLayout(root);
            Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root); PlotLayout(root);
            page.SelectedAxis!.Title = "跨导航草稿";
            foreach (var button in Descendants<Button>(view).Where(b => b.IsVisible))
            {
                var pos = button.TranslatePoint(new Point(), root);
                Assert(pos.X >= 0 && pos.X + button.ActualWidth <= root.ActualWidth + 1, "工位曲线页中按钮超出窗口。");
            }
            page.OpenColorCommand.Execute("axis");PlotLayout(root);
            setting.AddStation(new StationInfoBase { Description = "测试工位" }); PlotLayout(root);
            Assert(!page.IsColorOpen,"离开公共参数后颜色浮层没有关闭。");
            var station = (ConditionBaseViewModel)((ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
            Assert(page.Types.Count == 0 && page.Station?.Id != firstStation.Id, "新工位继承了其他工位的曲线草稿。");
            setting.CurrentStation = firstStation; PlotLayout(root);
            Assert(page.SelectedAxis!.Title == "跨导航草稿", "切回原工位丢失草稿。");
            setting.NavigateConditionRegionCommand.Execute(nameof(CommonParamView)); PlotLayout(root);
            setting.CurrentStation = firstStation; PlotLayout(root);
            Assert(ReferenceEquals(view, ActiveView(manager, RegionConstant.ConditionRegion)) && page.SelectedAxis!.Title == "跨导航草稿", "工位子导航未复用视图或丢失草稿。");
            home.Close();
        });
    }

    private static void TestCurvilinearHomepage()
    {
        WithPlotFile(path =>
        {
            var context = new AppContext(path) { Condition = OperationConfiguration(1, 1) };
            context.Condition.StationConditions[0].FlowConfiguration!.Nodes.Add(new() { ActionId = "builtin.liv", Name = "LIV 扫描" });
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var view = new OperationView { DataContext = page };
            using var host = ThemeHost(view);
            using var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            try
            {
                Complete(() => page.LoadedCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                Assert(page.Charts.Count == 0, "未关联的 Action 不应自动生成图表。");
                var editor = CreateCurveEditor(context); Complete(() => editor.LoadedCommand.ExecuteAsync(null), view);
                CreatePlotDraft(editor, "SPECTRUM");
                editor.SelectedType!.ActionIds.Add("builtin.osa"); var spectrumId = editor.SelectedType.ConfigId;
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                var chart = page.Stations[0].Charts.Single(c => c.ActionId == "builtin.osa");
                chart.Series = [new OperationCurveSeries("测量数据", [850, 851, 852], [-60, -15, -55]) { SourceKey = "intensity" }];
                PlotLayout(view, 1920, 1080);
                var actual = Descendants<OperationPlot>(view).Single(p => p.IsVisible && p.PlotControl is not null);
                Assert(actual.ConfigurationId == spectrumId && ReferenceEquals(actual.ConfigurationService, TestPlotStore(context)), "首页实际曲线未接入所属工位类型库。");
                Assert(actual.ConfiguredAxes is not null && actual.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 1, "关联后未使用工位类型绘制测量数据。");
                editor.SelectedType.Title = "光谱配置同步验证";
                editor.SelectedType.ShowTitle = true;
                editor.SelectedType.Axes[0].Title = "更新波长 (nm)";
                editor.SelectedType.Series[0].Width = "4";
                editor.SelectedType.Series[0].Color = "#E58FA8";
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                chart = page.Stations[0].Charts.Single(c => c.ActionId == "builtin.osa");
                actual = Descendants<OperationPlot>(view).Single(p => p.IsVisible && ReferenceEquals(p.DataContext, chart));
                var line = actual.PlotControl!.Plot.GetPlottables<Scatter>().Single();
                Assert(line.LineWidth == 4 && ((ScottPlot.AxisPanels.AxisBase)actual.ConfiguredAxes!["x1"]).LabelText == "更新波长 (nm)", "编辑器保存后首页实际曲线没有更新。");
                Assert(actual.PlotControl.Plot.Axes.Title.Label.Text.Contains("光谱配置同步验证"), "图表标题没有应用到实际曲线。");
                PlotPreview(view, "curvilinear-homepage-applied.png");
                chart.PlotConfigId = "EA"; PlotLayout(view, 1920, 1080);
                Assert(actual.ConfiguredAxes is null && actual.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 1, "切换到未配置类型应清理已配置的轴并使用基础样式。");
                CreatePlotDraft(editor, "EA"); Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                chart.PlotConfigId = editor.SelectedType!.ConfigId; PlotLayout(view, 1920, 1080);
                Assert(actual.ErrorText.Contains("curve1") && !actual.PlotControl!.Plot.GetPlottables<Scatter>().Any(), "不匹配的数据键不应显示为其它 Series。");
                var run = new OperationRunData(Guid.NewGuid(), Guid.NewGuid(), "LIV 测试", 1, 1, []);
                run.BeginChip(1); run.BeginAction("builtin.liv", Guid.NewGuid()); run.RecordLiv([0, 20, 40], [0, 8, 25], [0, 1.2, 1.8]);
                chart.PlotConfigId = spectrumId;
                CreatePlotDraft(editor, "LIV");
                editor.SelectedType!.ActionIds.Add("builtin.liv"); var livId = editor.SelectedType.ConfigId;
                editor.SelectedType!.Name = "自定义 LIV 显示名";
                editor.AddAxisCommand.Execute("X"); var currentAxis = editor.SelectedAxis!;
                editor.AddAxisCommand.Execute("Y"); var powerAxis = editor.SelectedAxis!;
                powerAxis.AutoRange = false; powerAxis.Minimum = "0"; powerAxis.Maximum = "60";
                editor.SelectedType.Series[0].XAxisId = currentAxis.Id; editor.SelectedType.Series[0].YAxisId = powerAxis.Id;
                editor.SelectedType.Series[0].Width = "5";
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                var livChart = page.Stations[0].Charts.Single(c => c.ActionId == "builtin.liv");
                livChart.Series = run.Capture().Curves[run.CurrentChartKey]; PlotLayout(view, 1920, 1080);
                actual = Descendants<OperationPlot>(view).Single(p => p.IsVisible && ReferenceEquals(p.DataContext, livChart));
                var livLines = actual.PlotControl!.Plot.GetPlottables<Scatter>().ToArray();
                Assert(livLines.Length == 2 && livLines[0].LineWidth == 5 && ReferenceEquals(livLines[0].Axes.XAxis, actual.ConfiguredAxes![currentAxis.Id]) && ReferenceEquals(livLines[0].Axes.YAxis, actual.ConfiguredAxes[powerAxis.Id]) && ReferenceEquals(livLines[1].Axes.YAxis, actual.ConfiguredAxes["y2"]), "LIV 应按配置 ID 和 power/voltage 数据键匹配，各自绑定所选轴，不依赖显示名称。");
                Assert(actual.ConfiguredAxes![powerAxis.Id].Max == 60 && actual.ErrorText.Length == 0, "首页 LIV 未应用配置范围或保留了缺失配置提示。");
                PlotPreview(view, "curvilinear-liv-applied.png");
                editor.NewTypeCommand.Execute(null); editor.TypeName = "自定义显示配置"; editor.ConfirmTypeCommand.Execute(null); var customId = editor.SelectedType!.ConfigId;
                editor.AddAxisCommand.Execute("X"); editor.AddAxisCommand.Execute("Y"); editor.AddSeriesCommand.Execute(null);
                editor.SelectedSeries!.SourceKey = "power"; editor.SelectedSeries.Name = "自定义光功率"; editor.SelectedSeries.Width = "6";
                editor.SelectedType.YAxes.Single().TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove;
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                Assert(actual.EffectiveConfigurationId == livId, "新建独立配置不能提前改变实际图的应用关系。");
                editor.SelectedType.ActionIds.Add("builtin.liv"); PlotLayout(view, 1920, 1080);
                Assert(actual.EffectiveConfigurationId == livId, "未保存关联不应改变首页。");
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view);
                Assert(editor.ErrorMessage.Contains("多个"), "跨类型重复关联必须阻止保存。");
                Complete(() => TestPlotStore(context).SaveAsync(TestPlotStore(context).Find(livId)! with { ActionIds = [] }), view);
                Assert(page.Stations[0].Charts.All(c => c.ActionId != "builtin.liv"), "解除关联后仍生成图表。");
                Complete(() => editor.SaveCommand.ExecuteAsync(null), view); PlotLayout(view, 1920, 1080);
                livChart = page.Stations[0].Charts.Single(c => c.ActionId == "builtin.liv");
                livChart.Series = run.Capture().Curves[run.CurrentChartKey]; PlotLayout(view, 1920, 1080);
                actual = Descendants<OperationPlot>(view).Single(p => p.IsVisible && ReferenceEquals(p.DataContext, livChart));
                Assert(editor.ErrorMessage.Length == 0 && actual.EffectiveConfigurationId == customId && actual.PlotControl!.Plot.GetPlottables<Scatter>().Single().LineWidth == 6, "切换 Action 关联未更新实际 LIV。");
                Assert(actual.HorizontalTitles.Count == 1, "首页未使用横排 Y 轴标题。");
                var copy = livChart.Copy();
                Assert(copy.ActionId == "builtin.liv" && copy.PlotConfigId == customId && copy.ConfigurationSnapshot!.ConfigId == customId, "复制图表必须保留来源与配置快照。");
                PlotPreview(view, "curvilinear-custom-applied.png");
                page.DetailTab = 1; PlotLayout(view, 1920, 1080);
                Assert(page.Charts.Single(c => c.Key == livChart.Key).PlotConfigId == customId, "历史页重建图表丢失配置 ID。");
                page.PinStationCommand.Execute(page.Stations[0]); page.ComparisonKind = customId; page.DetailTab = 2; PlotLayout(view, 1920, 1080);
                var comparison = Descendants<OperationPlot>(view).Single(p => p.IsVisible && p.PlotControl is not null);
                Assert(comparison.EffectiveConfigurationId == customId && comparison.PlotControl!.Plot.GetPlottables<Scatter>().Single().LineWidth == 6, "对比页未使用所属工位类型。");
                Assert(comparison.HorizontalTitles.Count == 1, "对比页未使用相同的横排标题布局。");
                Assert(errors.Messages.Count == 0, "首页类型配置绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }

    private static void TestCurvilinearBindings()
    {
        WithPlotFile(path =>
        {
            var store = new PlotTypeConfigurationService(path + "-plot-types"); var root = new Border();
            var draft = PlotTestFixtures.Create("CUSTOM", "自定义", "LIV") with { ActionIds = ["builtin.liv"] };
            Complete(() => store.SaveAsync(draft), root);
            var before = File.ReadAllText(path + "-plot-types");
            AssertThrows<ArgumentException>(() => Complete(() => store.SaveAsync(draft with { ConfigId = "OTHER" }), root));
            Assert(File.ReadAllText(path + "-plot-types") == before, "关联冲突不能覆盖已有配置。");
            using (var locked = new FileStream(path + "-plot-types", FileMode.Open, FileAccess.Read, FileShare.Read))
                AssertThrows<IOException>(() => Complete(() => store.SaveAsync(store.Find("CUSTOM")! with { ActionIds = [] }), root));
            Assert(store.FindForAction("builtin.liv")?.ConfigId == "CUSTOM", "失败的保存改变了关联。");
            Complete(() => store.SaveAsync(store.Find("CUSTOM")! with { Name = "重命名" }), root);
            var restored = new PlotTypeConfigurationService(path + "-plot-types"); Complete(restored.InitializeAsync, root);
            Assert(restored.FindForAction("builtin.liv")?.Name == "重命名", "重命名或重启丢失稳定 ID 与关联。");
            Assert(!File.ReadAllText(path + "-plot-types").Contains("UsageBindings"), "新版不能写入旧场景字段。");
        });
    }
}
