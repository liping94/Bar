using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void SeedOperationPlotTypes(AppContext context)
    {
        Complete(async () =>
        {
            await context.InitParam;
            foreach (var station in context.Condition!.StationConditions)
            foreach (var (id, action) in new[] { ("SPECTRUM", "builtin.osa"), ("LIV", "builtin.liv"), ("IRVR", "builtin.irvr") })
                if (context.GetPlotTypes(station.Id).Find(id) is null)
                    await context.GetPlotTypes(station.Id).SaveAsync(PlotTestFixtures.Create(id, id, id) with { ActionIds = [action] });
        }, new Grid());
    }
    private static FlowEditorServices OperationServices() => new(new ActionCatalog(typeof(DelayAction).Assembly),
        new CSharpScriptService(typeof(OperationRunData).Assembly, typeof(StationCondition).Assembly), type => (IFlowAction)Activator.CreateInstance(type)!);

    private static StationCondition OperationStation(FlowEditorServices services, int index, int points = 2, int delay = 0)
    {
        var graph = FlowConfiguration.CreateEmpty();
        graph.Nodes[0].Mode = graph.Nodes[1].Mode = FlowExecutionMode.Script;
        graph.Nodes[0].Script = "Context.Log(\"TEST:START\");";
        graph.Nodes[1].Script = "Context.Log(\"TEST:END\");";
        var node = services.Catalog.Find("builtin.osa")!.CreateNode(0, 0);
        node.Mode = FlowExecutionMode.Script;
        node.Script = $"await Task.Delay({delay}, CancellationToken);" + """
            var data = Context.GetData<BarChip.Flow.OperationRunData>();
            Context.Log("TEST:POINT:" + data.ChipNumber + ":" + data.SpectralPoint.Position);
            data.RecordSpectrum(new double[] { 1300, 1301, 1302, 1303, 1304 }, new double[] { -30, -20, -8, -22, -33 });
            data.SetVerdict(data.ChipNumber != 2);
            data.Power = data.SpectralPoint.Value;
            """;
        graph.Nodes.Add(node);
        graph.Connections.Add(new() { SourceId = graph.Nodes[0].Id, TargetId = node.Id });
        graph.Connections.Add(new() { SourceId = node.Id, TargetId = graph.Nodes[1].Id });
        var station = new StationCondition { Id = Guid.NewGuid(), Info = new() { Index = index, Description = $"工位 {index + 1:00}" }, FlowConfiguration = graph };
        for (var i = 0; i < points; i++) station.SpectralCondition!.ConditionItems.Add(new SingleConditionWithIth
            { Name = $"光谱 {i + 1}", Index = 1, Value = 100 + i * 50, AddFunItem = new() { AddMode = BarChip.Common.Enums.FuncAddMode.SpecifiedCur } });
        return station;
    }
    private static void TestOperationModes()
    {
        WithParameterFile(path =>
        {
            FlowResources(); var services = OperationServices(); var root = new Grid();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { ChipsPerBar = 3, SlotsPerColumn = 3, MagazineColumns = 1 };
            context.Condition.StationConditions.Add(OperationStation(services, 0));
            context.Condition.StationConditions.Add(OperationStation(services, 1, 3));
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            SeedOperationPlotTypes(context);
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            TrialTask(root, async () =>
            {
                await page.LoadedCommand.ExecuteAsync(null);
                Assert(page.Stations.Count == 2 && page.Stations[0].Charts.Count == 2 && page.Stations[1].Charts.Count == 3, "工位或光谱图未来自配置");
                page.SlotInput = "1,1,2-3"; page.SpecifySlotsCommand.Execute(null);
                Assert(page.Bars.Count(b => b.IsSelected) == 3, "重复孔号未去重");
                page.SlotInput = "0,2"; page.SpecifySlotsCommand.Execute(null);
                Assert(page.Bars.All(b => b.IsSelected), "非法范围改变了选择");
                page.SelectMagazineCommand.Execute(new MagazineSelection(new[] { page.Bars[2] }, MagazineSelectionMode.Remove));
                Assert(!page.Bars[2].IsSelected, "移除选择失败");
                page.InspectBarCommand.Execute(page.Bars[2]);
                Assert(page.Bars.Take(2).All(b => b.IsSelected), "查看改变待测范围");
                await page.StartCommand.ExecuteAsync(null);
                Assert(page.Message == "", page.Message);
                Assert(page.CompletedBars == 2 && page.CompletedChips == 6 && page.RecordCount == 12 && page.Yield == "66.7%", "依次模式统计重复计数");
                Assert(page.Bars.Take(2).All(b => b.Stages.All(s => s.CompletedChips == 3 && s.EndCompleted)), "未完成整根 Bar 即跨工位");
                foreach (var bar in page.Bars.Take(2))
                {
                    var rows = page.Results.Where(r => r.Bar.Id == bar.Id).OrderBy(r => r.Time).ToArray();
                    Assert(rows.Take(3).All(r => r.StationId == page.Stations[0].Id) && rows.Skip(3).All(r => r.StationId == page.Stations[1].Id), "Bar 工位顺序错误");
                }
                Assert(page.Results.Reverse().Select(r => r.Bar.Id).SequenceEqual(
                    page.Bars.Take(2).SelectMany(b => Enumerable.Repeat(b.Id, 6))), "依次测试并行推进了多根 Bar");
                Assert(page.Logs.Count(l => l.Message == "TEST:START") == 4 && page.Logs.Count(l => l.Message == "TEST:END") == 4
                    && page.Logs.Count(l => l.Message.StartsWith("TEST:POINT:")) == 30, "开始/结束或光谱点测试次数错误");
                Assert(page.CreateCsv().Split(Environment.NewLine).Length == 13, "CSV 丢失数据");
                page.ResultStationKey = page.Stations[1].Id.ToString(); page.ResultChip = "2";
                Assert(page.Results.Count == 2 && page.Results.All(r => r.Verdict == "NG"), "结果筛选错误");
                page.ResultStationKey = ""; page.ResultChip = "";
                var draft = page.CreateSettingsDraft(); draft.Rows = "4";
                await draft.SaveCommand.ExecuteAsync(null);
                Assert(draft.Result, draft.ErrorMessage);
                page.Settings!.Mode = OperationMode.Independent;
                page.SlotInput = "1-2"; page.SpecifySlotsCommand.Execute(null);
                Assert(page.Stations.All(s => s.PendingCount == 2 && s.StartCommand.CanExecute(null)), "独立工位没有使用同一份公共范围");
                await page.StartCommand.ExecuteAsync(null);
                Assert(page.CompletedBars == 4 && page.CompletedChips == 12 && page.RecordCount == 24,
                    $"设备累计统计错误或丢失历史结果：Bar={page.CompletedBars}, Chip={page.CompletedChips}, 记录={page.RecordCount}");
                Assert(page.Bars.Take(2).All(b => b.Stages.Count == 2 && b.Stages.All(s => s.EndCompleted && s.CompletedChips == 3)), "各独立工位未测试相同范围");
                Assert(page.Bars[2].State == OperationState.Idle && page.Bars[2].Stages.Count == 0, "独立模式启动了未选择的 Bar");
                Assert(page.Stations.All(s => !s.StartCommand.CanExecute(null)), "已完成的工位允许重复测试相同 Bar");
                var stationVm = page.Stations[0]; context.Condition.StationConditions.Move(0, 1);
                Assert(ReferenceEquals(page.Stations[1], stationVm), "配置重排丢失工位状态");
                stationVm.Model.SpectralCondition!.ConditionItems.Clear();
                Assert(stationVm.Charts.Count == 0, "删除光谱点后残留图表");
                context.Condition.StationConditions.Clear();
                Assert(page.Stations.Count == 0 && !page.StartCommand.CanExecute(null), "空配置补造工位或允许启动");
                foreach (var count in new[] { 1, 2, 8, 32, 100 })
                {
                    context.Condition.StationConditions.Clear();
                    for (var i = 0; i < count; i++) context.Condition.StationConditions.Add(OperationStation(services, i, i % 4));
                    Assert(page.Stations.Count == count && page.Stations.All(s => s.Charts.Count == 0), "新增工位继承了其他工位曲线。");
                    foreach (var station in context.Condition.StationConditions)
                        await context.GetPlotTypes(station.Id).SaveAsync(PlotTestFixtures.Create("SPECTRUM", "SPECTRUM", "SPECTRUM") with { ActionIds = ["builtin.osa"] });
                    Assert(page.Stations.All(s => s.Charts.Count == s.Model.SpectralCondition!.ConditionItems.Count), "任意工位数量或图表配置错误");
                }
            });
        });
    }

    private static void TestOperationChartConfiguration()
    {
        WithParameterFile(path =>
        {
            var services = OperationServices();
            var station = OperationStation(services, 0, 2);
            var context = new AppContext(path) { Condition = new() };
            context.Condition.StationConditions.Add(station);
            SeedOperationPlotTypes(context);
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            var root = new Grid(); Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            Assert(page.Charts.Count == 2 && page.Charts.All(c => c.ActionId == "builtin.osa") && page.Charts.Select(c => c.Key).Distinct().Count() == 2, "光谱点没有生成独立首页图表。");
            var liv = services.Catalog.Find("builtin.liv")!.CreateNode(0, 0);
            var irvr = services.Catalog.Find("builtin.irvr")!.CreateNode(0, 0);
            station.FlowConfiguration!.Nodes.Add(liv); station.FlowConfiguration.Nodes.Add(irvr);
            context.NotifyStationConfigurationChanged(station.Id);
            Assert(page.Charts.Select(c => c.ActionId).SequenceEqual(new[] { "builtin.osa", "builtin.osa", "builtin.liv", "builtin.irvr" }), "LIV、光谱和 IRVR 不能按节点顺序同时显示。");
            Assert(page.Charts.Select(c => c.PlotConfigId).SequenceEqual(new[] { "SPECTRUM", "SPECTRUM", "LIV", "IRVR" }), "图表丢失所属工位曲线配置关联。");
            station.FlowConfiguration.Nodes.Add(services.Catalog.Find("builtin.liv")!.CreateNode(0, 0));
            context.NotifyStationConfigurationChanged(station.Id);
            Assert(page.Charts.Count(c => c.ActionId == "builtin.liv") == 2 && page.Charts.Select(c => c.Key).Distinct().Count() == 5, "多个 LIV 节点未生成独立图表。");
            liv.Parameters["ActionTimes"] = "3";
            context.NotifyStationConfigurationChanged(station.Id);
            Assert(page.Charts.Count(c => c.NodeId == liv.Id) == 3 && page.Charts.Select(c => c.Key).Distinct().Count() == 7, "LIV 执行次数没有生成独立实例。");
            station.FlowConfiguration.Nodes.Remove(liv);
            station.FlowConfiguration.Nodes.Remove(station.FlowConfiguration.Nodes.Last());
            station.SpectralCondition!.ConditionItems.RemoveAt(1);
            context.NotifyStationConfigurationChanged(station.Id);
            Assert(page.Charts.Select(c => c.ActionId).SequenceEqual(new[] { "builtin.osa", "builtin.irvr" }), "删除节点或光谱点后首页图表没有同步。");
        });
    }
    private static void TestOperationControl()
    {
        WithParameterFile(path =>
        {
            var services = OperationServices(); var root = new Grid();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { Mode = OperationMode.Independent, ChipsPerBar = 6, SlotsPerColumn = 3, MagazineColumns = 1 };
            context.Condition.StationConditions.Add(OperationStation(services, 0, 2, 120));
            context.Condition.StationConditions.Add(OperationStation(services, 1, 2, 30));
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            TrialTask(root, async () =>
            {
                await page.LoadedCommand.ExecuteAsync(null);
                page.SlotInput = "1,3"; page.SpecifySlotsCommand.Execute(null);
                var a = page.Stations[0].StartCommand.ExecuteAsync(null); var b = page.Stations[1].StartCommand.ExecuteAsync(null);
                // 首次并行启动包含两个脚本的冷编译；暂停/恢复的后续等待仍使用原来的 8 秒限制。
                try { await AwaitTrial(() => page.Stations[0].RecordCount >= 1, 30); }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"独立启动失败：Mode={page.Settings?.Mode}；Message={page.Message}；"
                        + $"A={a.Status}/{page.Stations[0].State}，B={b.Status}/{page.Stations[1].State}；"
                        + string.Join(" | ", page.Logs.Select(l => l.Message)), ex);
                }
                page.Stations[0].PauseCommand.Execute(null);
                Assert(!page.CanChooseMagazine && !page.NewMagazineTypeCommand.CanExecute(null)
                    && !page.SwitchMagazineCommand.CanExecute(page.MagazineTypes[0]), "暂停期间仍能更换料盒规格。");
                page.OpenSettingsCommand.Execute(null);
                Assert(page.MagazineDraft!.IsReadOnly && !page.MagazineDraft.SaveCommand.CanExecute(null), "运行期间料盒设置未锁定。");
                page.CloseMagazineSettingsCommand.Execute(null);
                var mode = page.Settings!.Mode; page.Settings.Mode = OperationMode.Sequential;
                Assert(page.Settings.Mode == mode && !page.ClearSelectionCommand.CanExecute(null)
                    && !page.Bars[0].CanSelect && !page.Bars[2].CanSelect, "公共测试范围或模式未锁定");
                await b; await Task.Delay(280);
                var count = page.Stations[0].RecordCount; await Task.Delay(300);
                Assert(page.Stations[0].RecordCount == count && page.Bars[0].Stages[1].State == OperationState.Completed
                    && page.Bars[2].Stages[1].State == OperationState.Completed, "独立暂停影响另一工位或仍产出记录");
                page.Stations[0].ResumeCommand.Execute(null);
                await AwaitTrial(() => page.Stations[0].RecordCount > count);
                page.Stations[0].StopCommand.Execute(null); await a;
                Assert(page.Bars[0].State == OperationState.Interrupted && page.Bars[2].State == OperationState.Idle
                    && !page.Bars[0].Stages[0].EndCompleted && page.RecordCount > 0 && !page.IsBusy, "停止未保留结果/待测 Bar 或补执行结束");
                Assert(page.Logs.Count(l => l.Message == "TEST:END") == 2, "中断工位执行了结束脚本");
                context.Condition.StationConditions[0].FlowConfiguration!.Nodes.Last().Script = "Context.Log(\"没有返回数据\");";
                page.SlotInput = "3"; page.SpecifySlotsCommand.Execute(null); await page.Stations[0].StartCommand.ExecuteAsync(null);
                Assert(page.Bars[2].State == OperationState.Failed && page.Message.Contains("未返回测量数据") && !page.Bars[2].Stages[0].EndCompleted,
                    "缺少数据被当作测试成功");
            });
        });
    }
    private static void TestOperationView()
    {
        WithParameterFile(path =>
        {
            FlowResources(); var services = OperationServices();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { Product = "DFB-1310", Batch = "LOT-20261022", Wafer = "W08", ChipsPerBar = 60 };
            for (var i = 0; i < 8; i++) context.Condition.StationConditions.Add(OperationStation(services, i, i == 0 ? 3 : 2));
            SeedOperationPlotTypes(context);
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            var view = new OperationView { DataContext = page, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            var host = new Window { Content = view, Width = 1920, Height = 1080, Left = -32000, Top = -32000,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
            void Arrange(int width = 1920, int height = 1080)
            {
                host.Width = width; host.Height = height;
                host.Measure(new Size(width, height)); host.Arrange(new Rect(0, 0, width, height)); host.UpdateLayout();
                view.Width = width; view.Height = height;
                view.Measure(new Size(width, height)); view.Arrange(new Rect(0, 0, width, height)); view.UpdateLayout();
                var frame = new System.Windows.Threading.DispatcherFrame();
                view.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame); view.UpdateLayout();
            }
            void Save(string name)
            {
                var directory = Environment.GetEnvironmentVariable("BAR_FLOW_PREVIEW_DIR");
                if (string.IsNullOrWhiteSpace(directory)) return;
                System.IO.Directory.CreateDirectory(directory); RenderOperation(view, System.IO.Path.Combine(directory, name));
            }
            try
            {
                host.Show(); TrialTask(view, () => page.LoadedCommand.ExecuteAsync(null));
                page.SlotInput = "1-5,8-10"; page.SpecifySlotsCommand.Execute(null);
                Arrange();
                var commandBar = (Border)view.FindName("CommandBar"); var batchBar = (Border)view.FindName("BatchBar");
                Assert(batchBar.TranslatePoint(new Point(0, batchBar.ActualHeight), view).Y - commandBar.TranslatePoint(new Point(), view).Y <= 140, "顶部超出 140 DIP。");
                var mode = (ComboBox)view.FindName("TestModeSelector");
                Assert(Descendants<ComboBox>(commandBar).Single() == mode && mode.SelectedValue.Equals(page.Settings!.Mode), "模式选择器未移入首页或绑定丢失。");
                Assert(!Descendants<TextBlock>(commandBar).Any(t => t.Text == "生产工作台"), "仍显示多余的工作台标题。");
                foreach (var input in Descendants<TextBox>(batchBar))
                    AssertDefaultInputStyle(input);
                foreach (var input in Descendants<ComboBox>(view)) AssertDefaultInputStyle(input);
                var stationList = (ListBox)view.FindName("StationList");
                var stationStrip = (Border)view.FindName("StationStrip");
                Assert(!Descendants<TextBox>(stationStrip).Any(), "工位栏仍显示搜索框。");
                Assert(!Descendants<ComboBox>((FrameworkElement)stationList.Parent).Any(), "工位栏仍有状态筛选。");
                Assert(Descendants<StackPanel>(stationList).Any(panel => panel.Orientation == Orientation.Horizontal)
                    && ScrollViewer.GetHorizontalScrollBarVisibility(stationList) == ScrollBarVisibility.Auto,
                    "工位卡片未改为横向平铺并支持滚动。");
                Assert(Descendants<ListBoxItem>(stationList).All(item => item.ActualHeight == 92 && item.ActualWidth == 188)
                    && Descendants<Grid>(stationList).Where(grid => grid.Name == "StationTask").All(grid => !grid.IsVisible),
                    "工位卡片应为 188×92，并为待机状态保留空任务位置。");
                Assert(stationStrip.ActualWidth > 1000 && stationStrip.ActualHeight >= 102 && stationStrip.ActualHeight < 135,
                    "工位横向区域没有延伸到主测试区域。");
                var progress = Descendants<ProgressBar>(stationList).ToArray();
                Assert(progress.Length == 8 && progress.All(bar => bar.IsVisible && bar.ActualHeight >= 3 && bar.Value == 0),
                    "待机工位没有保留空进度条。");
                Assert(stationList.Items.Count == page.Stations.Count, "工位列表没有显示全部工位。");
                var dockMaximizeButton = (Button)view.FindName("DockMaximizeButton");
                var dockToggleButton = (Button)view.FindName("DockToggleButton");
                Assert(dockMaximizeButton.Content is System.Windows.Shapes.Path && dockToggleButton.Content is System.Windows.Shapes.Path
                    && !string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(dockMaximizeButton))
                    && !string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(dockToggleButton)),
                    "抽屉全屏和收起按钮没有使用带无障碍名称的图标。");
                page.SelectedStation = page.Stations[1]; Arrange();
                Assert(ReferenceEquals(stationList.SelectedItem, page.Stations[1]), "横向工位卡片选中状态没有同步。");
                page.SelectedStation = page.Stations[0]; Arrange();
                var magazine = Descendants<BarChip.View.Uc.UcMatrix.MatrixGrid>(view).Single(g => g.IsVisible);
                var slots = Descendants<Border>(magazine).Where(b => Equals(b.Tag, "Slot")).ToArray();
                var first = slots.Single(b => ((OperationBarViewModel)b.DataContext).SlotNumber == 1);
                var third = slots.Single(b => ((OperationBarViewModel)b.DataContext).SlotNumber == 3);
                var start = first.TranslatePoint(new Point(2, 2), magazine);
                var end = third.TranslatePoint(new Point(third.ActualWidth - 2, third.ActualHeight - 2), magazine);
                MagazineSelectionBehavior.ApplyGesture(magazine, start, end, true, System.Windows.Input.ModifierKeys.None);
                Assert(page.Bars.Count(b => b.IsSelected) == 3, "实际孔位矩形命中或替换选择错误");
                MagazineSelectionBehavior.ApplyGesture(magazine, start, start, false, System.Windows.Input.ModifierKeys.Alt);
                Assert(!page.Bars[0].IsSelected, "Alt 未移除实际孔位");
                MagazineSelectionBehavior.ApplyGesture(magazine, start, start, false, System.Windows.Input.ModifierKeys.Control);
                Assert(page.Bars[0].IsSelected && page.Bars.Count(b => b.IsSelected) == 3, "Ctrl 累加选择错误");
                page.IsSelecting = false; MagazineSelectionBehavior.ApplyGesture(magazine, start, start, false, System.Windows.Input.ModifierKeys.None);
                Assert(page.DetailTab == 1 && page.Bars.Count(b => b.IsSelected) == 3, "浏览模式改变选择范围");
                page.IsSelecting = true; page.DetailTab = 0; Arrange();
                Assert(page.Charts.Count == 3 && !Descendants<ScottPlot.WPF.WpfPlot>(view).Any(), "光谱卡片数量错误或空图实例化 ScottPlot");
                Save("operation-wpf-empty.png");
                var x = Enumerable.Range(0, 161).Select(i => 850 + i * .0125).ToArray();
                foreach (var chart in page.Stations[0].Charts) chart.Series = new[] { new OperationCurveSeries("测试夹具", x, x.Select(v => -60 + 48 * Math.Exp(-Math.Pow((v - 851) / .2, 2)) + Math.Sin(v * 35) * .5).ToArray()) { SourceKey = "intensity" } };
                Arrange(); Save("operation-wpf-1920.png");
                foreach (var chart in Descendants<OperationPlot>(view).Where(chart => chart.IsVisible))
                {
                    Assert(chart.PlotControl is not null && chart.PlotControl.Plot.GetPlottables<ScottPlot.Plottables.Scatter>().Count() == 1,
                        "首页视觉检查应包含实际绘制的测量曲线。");
                    var card = Descendants<Border>(view).Single(border => border.Name == "ChartCardBody" && ReferenceEquals(border.DataContext, chart.DataContext));
                    Assert(Equals(chart.Surface, card.Background), "首页曲线与卡片底色不同，形成了嵌套色圈。");
                }
                page.PinStationCommand.Execute(page.Stations[0]); page.PinStationCommand.Execute(page.Stations[1]); Arrange();
                Assert(page.Charts.Count == 5, "对比丢失光谱点");
                Save("operation-wpf-compare.png");
                page.DetailTab = 0;
                foreach (var (width, height) in new[] { (1366, 768), (1200, 680) })
                {
                    Arrange(width, height);
                    Assert(OperationLayout.GetIsCompact(view) && view.ActualWidth == width && view.ActualHeight == height, "窄屏布局溢出");
                    foreach (var button in Descendants<Button>(commandBar).Concat(Descendants<Button>(batchBar)))
                    {
                        var position = button.TranslatePoint(new Point(), view);
                        Assert(position.X >= 0 && position.X + button.ActualWidth <= width, "顶部按钮超出窗口。");
                    }
                    Save($"operation-wpf-{width}.png");
                    var tabs = (TabControl)view.FindName("DockTabs"); tabs.SelectedIndex = 2; Arrange(width, height);
                    Assert(Descendants<BarChip.View.Uc.UcMatrix.MatrixGrid>(view).Any(g => g.IsVisible), "窄屏无法查看上料盒");
                    Save($"operation-wpf-magazine-{width}.png");
                    page.ToggleMagazineCommand.Execute(null); Arrange(width, height);
                    Save($"operation-wpf-magazine-expanded-{width}.png");
                    page.ToggleMagazineCommand.Execute(null);
                    tabs.SelectedIndex = 0;
                }
                page.InspectBarCommand.Execute(page.Bars[0]);
                foreach (var (width, height) in new[] { (1920, 1080), (1366, 768), (1200, 680) })
                {
                    Arrange(width, height);
                    var details = (Border)view.FindName("DetailsPanel");
                    var detailTabs = (TabControl)view.FindName("DetailTabs");
                    var chips = (ScrollViewer)view.FindName("ChipScroll");
                    Assert(detailTabs.TranslatePoint(new Point(), details).Y <= details.Padding.Top + 1
                        && Descendants<TextBlock>(details).Count(text => text.Text == page.SelectedBar!.Name) == 1,
                        "Bar 页签上方仍有重复标题行。");
                    Assert(chips.ScrollableHeight == 0 && Descendants<Button>(chips).Count() == 60,
                        $"{width} 下 60 颗 Chip 仍需滚动或被裁切。");
                    Save(width == 1920 ? "operation-wpf-bar.png" : $"operation-wpf-bar-{width}.png");
                }
                Arrange();
                var row = (RowDefinition)view.FindName("ResultRow");
                var splitter = (GridSplitter)view.FindName("DockSplitter");
                var heightBefore = row.ActualHeight;
                splitter.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
                splitter.RaiseEvent(new DragDeltaEventArgs(0, -80) { RoutedEvent = Thumb.DragDeltaEvent });
                splitter.RaiseEvent(new DragCompletedEventArgs(0, -80, false) { RoutedEvent = Thumb.DragCompletedEvent });
                Arrange();
                Assert(row.ActualHeight > heightBefore && page.DockHeight.IsAbsolute,
                    "拖动分隔条没有调整并保存记录抽屉高度。");
                heightBefore = row.ActualHeight;
                page.ToggleDockMaximizeCommand.Execute(null); Arrange();
                var workArea = (Grid)view.FindName("WorkArea");
                Assert(page.IsDockMaximized && row.Height.IsStar && row.ActualHeight > heightBefore
                    && workArea.RowDefinitions[0].ActualHeight == 0 && workArea.RowDefinitions[1].ActualHeight == 0,
                    "记录抽屉没有占满工作区，或上方工位和测试区域没有让出空间。");
                Assert(Equals(((System.Windows.Shapes.Path)dockMaximizeButton.Content).Data, view.FindResource("DockRestoreIcon")),
                    "全屏后全屏按钮没有切换为还原图标。");
                Save("operation-wpf-dock-fullscreen.png");
                page.ToggleDockMaximizeCommand.Execute(null); Arrange();
                Assert(!page.IsDockMaximized && Math.Abs(row.ActualHeight - heightBefore) < 1,
                    "全屏还原没有恢复记录抽屉的自定义高度。");
                page.ToggleDockCommand.Execute(null); Arrange();
                Assert(row.ActualHeight == 38 && Equals(((System.Windows.Shapes.Path)dockToggleButton.Content).Data, view.FindResource("DockExpandIcon")),
                    "底部折叠没有释放空间或展开图标没有更新。");
                page.ToggleDockCommand.Execute(null); Arrange();
                Assert(row.ActualHeight == heightBefore && Equals(((System.Windows.Shapes.Path)dockToggleButton.Content).Data, view.FindResource("DockCollapseIcon")),
                    "底部展开没有恢复自定义高度或收起图标没有更新。");
                page.DetailTab = 0;
                var theme = new ThemeService(path + "-theme");
                TrialTask(view, () => theme.SetThemeAsync(ThemeMode.Light)); Arrange(); Save("operation-wpf-light.png");
                TrialTask(view, () => theme.SetThemeAsync(ThemeMode.Dark)); Arrange();
                page.SelectedStation!.Model.Info!.Description = new string('长', 70);
                context.NotifyStationConfigurationChanged(page.SelectedStation.Id);
                page.Bars[0].Name = new string('B', 80); Arrange();
                Assert(view.ActualWidth == 1920 && ((FrameworkElement)view.Content).ActualWidth <= 1920, "长名称导致横向溢出");
                Assert(!errors.Messages.Any(), "首页绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); host.Close(); System.IO.File.Delete(path + "-theme"); }
        });
    }
}

internal sealed class OperationTestFactory(FlowEditorServices? services = null) : IOperationExecutionFactory
{
    public int Created { get; private set; }
    public Task<OperationExecutionService> GetAsync()
    {
        Created++;
        return Task.FromResult(new OperationExecutionService(services ?? throw new InvalidOperationException("测试未配置流程服务")));
    }
}
