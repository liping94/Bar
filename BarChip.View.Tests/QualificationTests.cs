using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using BarChip.Common.Models;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static QualificationRule ConfigureQualification(StationCondition station, GradeMetricTarget target,
        double min, double max, QualificationGroup group = QualificationGroup.Liv)
    {
        var key = GradeMetadata.Key(target);
        if (!station.Qualification.EnabledMetricKeys.Contains(key)) station.Qualification.EnabledMetricKeys.Add(key);
        var row = new QualificationRule { Group = group, Target = target, Min = min, Max = max };
        station.Qualification.Rules.Add(row); return row;
    }
    private static QualificationViewModel QualificationPage(AppContext context)
    {
        var station = context.Condition!.StationConditions[0];
        station.SpectralCondition!.ConditionItems.Add(new CustomConditionItem { Name = "光谱点 1", Value = 100 });
        station.SpectralCondition.ConditionItems.Add(new CustomConditionItem { Name = "光谱点 2", Value = 150 });
        var page = new QualificationViewModel(context); NavigatePage(page, station.Id); return page;
    }
    private static void TestQualificationEvaluation()
    {
        var station = CreateContext().Condition!.StationConditions[0];
        var rule = ConfigureQualification(station, new(nameof(ResultItem.Ith)), -2, 10);
        var plan = station.CreateQualificationPlan();
        foreach (var value in new[] { -2d, 0, 10 })
            Assert(new ResultItem { Ith = value }.EvaluateQualification(plan).IsQualified, "闭区间边界或零值没有通过。");
        foreach (var value in new[] { -2.01, 10.01 })
        {
            var result = new ResultItem { Ith = value }.EvaluateQualification(station);
            Assert(result.Status == QualificationStatus.Failed && result.Passed == false && result.Items[0].Value == value, "越界状态或明细丢失。");
        }
        foreach (var value in new double?[] { null, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
            Assert(new ResultItem { Ith = value }.EvaluateQualification(plan).Status == QualificationStatus.InvalidResult, "缺测或非有限值冒充有效数值。");
        rule.Min = rule.Max = 4;
        Assert(new ResultItem { Ith = 4 }.EvaluateQualification(station).IsQualified, "合格范围允许 Min == Max。");
        Assert(new ResultItem { Ith = 0 }.EvaluateQualification(plan).IsQualified && plan.Rules[0].Min == -2, "修改配置污染运行计划。");
        rule.Min = 5; AssertThrows<InvalidOperationException>(() => station.CreateQualificationPlan());
        rule.IsEnabled = false;
        var empty = new ResultItem().EvaluateQualification(station);
        Assert(empty.Status == QualificationStatus.NotConfigured && empty.Passed is null && !empty.IsQualified, "空规则不能默认为合格。");
        AssertThrows<ArgumentNullException>(() => ((ResultItem)null!).EvaluateQualification(plan));
        AssertThrows<ArgumentException>(() => new QualificationRuleDefinition(1, QualificationGroup.Osa, new(nameof(ResultItem.Ith)), "错误组", 0, 1));
        ConfigureGradeRule(station, new(nameof(ResultItem.Ith)), 0);
        Assert(new ResultItem { Ith = 1 }.EvaluateGrades(station).Single().Grade!.Number == 2, "分档仍需使用 [Min, Max)。");
    }
    private static void TestQualificationPoints()
    {
        var page = QualificationPage(CreateContext()); var station = page.Station!;
        var points = station.SpectralCondition!.ConditionItems;
        var target = new GradeMetricTarget(nameof(OsaPoint.CenterWavelength), nameof(ResultItem.OsaPoints), points[0].PointId);
        ConfigureQualification(station, target, 970, 980, QualificationGroup.Osa);
        ConfigureQualification(station, new(nameof(ResultItem.Ith)), 0, 5);
        var plan = station.CreateQualificationPlan();
        var result = new ResultItem { Ith = 1, OsaPoints = [new() { PointId = points[1].PointId, CenterWavelength = 999 }, new() { PointId = points[0].PointId, CenterWavelength = 980 }] };
        Assert(result.EvaluateQualification(plan).IsQualified, "光谱点应按稳定身份取值，包含 Max。");
        points.Move(0, 1); Assert(result.EvaluateQualification(plan).IsQualified, "配置重排改变判定。");
        result.Ith = 6; Assert(result.EvaluateQualification(plan).Status == QualificationStatus.Failed, "所有启用行必须同时满足。");
        result.OsaPoints = [result.OsaPoints[0]];
        Assert(result.EvaluateQualification(plan).Status == QualificationStatus.InvalidResult, "缺失点位未区分于普通越界。");
        result.OsaPoints = [new() { PointId = target.PointId!.Value, CenterWavelength = 975 }, new() { PointId = target.PointId.Value, CenterWavelength = 975 }];
        Assert(result.EvaluateQualification(plan).Items[0].Status == QualificationStatus.InvalidResult, "重复点位被任意选择。");
        station.Qualification.Rules[0].Group = QualificationGroup.Liv;
        AssertThrows<InvalidOperationException>(() => station.CreateQualificationPlan());
    }
    private static void TestQualificationLifecycle()
    {
        var context = CreateContext(); var page = QualificationPage(context); var station = page.Station!;
        Assert(page.Properties.Count == ExpectedGradePropertyCount(2) && page.Rules.Count == 0 && !page.Liv.AddRuleCommand.CanExecute(null), "初始页面应为空配置。");
        var ith = page.Properties.Single(p => p.PropertyName == nameof(ResultItem.Ith));
        var osa = page.Properties.First(p => p.Definition!.Target.PointId is not null);
        ith.IsEnabled = true; osa.IsEnabled = true;
        Assert(page.Rules.Count == 0 && page.Liv.AvailableMetrics.SequenceEqual(new[] { ith }) && page.Osa.AvailableMetrics.SequenceEqual(new[] { osa }), "左侧启用只能更新本组可选列表。");
        page.Liv.AddRuleCommand.Execute(null); var row = page.Rules.Single();
        Assert(row.SelectedMetric is null && !row.CanEditRange, "添加应生成空白行。");
        row.SelectedMetric = osa; Assert(row.SelectedMetric is null, "LIV 允许选择 OSA 属性。");
        row.SelectedMetric = ith; row.Min = "3"; row.Max = "65";
        page.Liv.AddRuleCommand.Execute(null); var second = page.Liv.Rules[1]; second.SelectedMetric = ith; second.Min = "2"; second.Max = "70";
        ith.IsEnabled = false; row.SelectedMetric = null;
        Assert(row.Model.Target == ith.Definition!.Target && row.Min == "3" && row.HasMissingSelection && row.IsEnabled && page.HasError, "停用属性应保留行、目标、范围及行启用状态。");
        ith.IsEnabled = true; Assert(row.SelectedMetric == ith && !page.HasError, "重新启用没有恢复。");
        row.IsEnabled = false; Assert(ith.IsEnabled, "右侧停用影响左侧。");
        second.RemoveCommand.Execute(null); Assert(ith.IsEnabled && page.Rules.Count == 1, "右侧删除影响左侧。");
        page.EnableAllCommand.Execute(null); page.DisableAllCommand.Execute(null);
        Assert(page.Rules.Count == 1 && row.Min == "3" && !row.IsEnabled, "全选/清空改变判断行。");
        osa.IsEnabled = true; page.Osa.AddRuleCommand.Execute(null); var osaRow = page.Osa.Rules.Single();
        osaRow.SelectedMetric = osa; osaRow.Min = "970"; osaRow.Max = "980";
        var point = station.SpectralCondition!.ConditionItems[0]; station.SpectralCondition.ConditionItems.Remove(point);
        Assert(osaRow.HasMissingSelection && osaRow.Min == "970", "删除点位丢失原范围。");
        station.SpectralCondition.ConditionItems.Add(point); Assert(osaRow.SelectedMetric == osa, "恢复点位未恢复目标。");
        var other = page.Properties.First(p => p.Definition!.Target.PointId != point.PointId && p.Definition.Target.PointId is not null);
        other.IsEnabled = true; osaRow.SelectedMetric = other; Assert(osaRow.Min == "" && osaRow.Max == "", "切换判断属性未清空范围。");
        NavigatePage(page, context.Condition!.StationConditions[1].Id); Assert(page.Rules.Count == 0 && page.Properties.Count == 8, "工位间串用配置。");
        point.Name = "已离开工位"; Assert(page.Properties.Count == 8, "旧工位事件未解绑。");
        NavigatePage(page, station.Id); Assert(page.Rules.Count == 2, "回到工位未恢复行。");
        context.RemoveStation(station); Assert(!page.HasStation && page.Rules.Count == 0, "删除工位未清空页面。");
    }
    private static void TestQualificationPersistence()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition }; context.InitParam.GetAwaiter().GetResult();
            var page = QualificationPage(context); var ith = page.Properties.First(); ith.IsEnabled = true; page.Liv.AddRuleCommand.Execute(null);
            var row = page.Rules.Single(); row.SelectedMetric = ith; row.Min = "3"; row.Max = "65";
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "统一保存失败。"); var saved = File.ReadAllText(path);
            row.Min = "not-a-number"; AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            Assert(File.ReadAllText(path) == saved && row.Min == "not-a-number", "非法输入被吞掉或覆盖原文件。");
            row.Min = "3"; ith.IsEnabled = false;
            AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            row.IsEnabled = false; Assert(context.SaveAsync().GetAwaiter().GetResult(), "停用行应允许保留范围。");
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult(); var settings = restored.Condition!.StationConditions[0].Qualification;
            Assert(settings.Rules.Count == 1 && settings.Rules[0].Min == 3 && settings.Rules[0].Target == row.Model.Target && settings.EnabledMetricKeys.Count == 0, "属性列表和行状态没有独立持久化。");
            var legacy = JsonConvert.DeserializeObject<ProcessCondition>("{\"StationConditions\":[{}]}")!; legacy.NormalizeStations();
            Assert(legacy.StationConditions[0].Qualification.Rules.Count == 0, "旧配置应生成空条件。");
        });
    }
    private static void TestQualificationAction()
    {
        var station = CreateContext().Condition!.StationConditions[0];
        ConfigureQualification(station, new(nameof(ResultItem.Ith)), 3, 65); ConfigureGradeRule(station, new(nameof(ResultItem.Ith)), 0);
        var run = new OperationRunData(station.Id, Guid.NewGuid(), "Bar", 1, 2, []); run.BeginChip(1); run.Result.Ith = 65;
        var action = new GradeChargeAction();
        var process = new ProcessDefinition("判定").Add(new StationDefinition("工位").WithSettings(station).Add(action));
        var outcome = new ProcessRunner<OperationRunData>(process).RunAsync(run).GetAwaiter().GetResult();
        Assert(outcome.State == FlowExecutionState.Completed && run.Passed == true && run.Qualification!.IsQualified
            && run.Grades[0].Status == GradeMatchStatus.NG, "实际 Action 未调用扩展方法，或分档 NG 错误覆盖合格结论。");
        var captured = run.Capture(); run.Result.Ith = 999; run.BeginChip(2);
        Assert(captured.Qualification!.Items[0].Value == 65 && captured.Result.Ith == 65 && run.Qualification is null && run.Grades.Count == 0, "Chip 快照共享或跨 Chip 污染。");
        run.Result.Ith = 10; run.SetVerdict(false);
        new ProcessRunner<OperationRunData>(process).RunAsync(run).GetAwaiter().GetResult(); Assert(run.Passed == false, "合格判断覆盖此前 NG。");
        var scripts = new CSharpScriptService(typeof(StationCondition).Assembly);
        const string source = "using BarChip.Common.Models; var d = Context.GetData<BarChip.Flow.OperationRunData>(); var s = Context.GetStationSettings<IResultEvaluationSettings>(); d.RecordEvaluation(d.Result.EvaluateQualification(s), d.Result.EvaluateGrades(s));";
        Assert(scripts.Check(source).All(d => !d.IsError), "脚本无法编译扩展方法。");
        var scriptAction = new QualificationScriptAction(scripts, source);
        run.BeginChip(1); run.Result.Ith = null;
        var scriptProcess = new ProcessDefinition("脚本判定").Add(new StationDefinition("工位").WithSettings(station).Add(scriptAction));
        outcome = new ProcessRunner<OperationRunData>(scriptProcess).RunAsync(run).GetAwaiter().GetResult();
        Assert(outcome.State == FlowExecutionState.Completed && run.Passed == false && run.Qualification!.Status == QualificationStatus.InvalidResult, "脚本缺测没有返回无效状态。");
    }
    private sealed class QualificationScriptAction(CSharpScriptService scripts, string source) : IFlowAction
    {
        public string Name => "扩展方法脚本";
        public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken) => scripts.ExecuteAsync(source, context, new Dictionary<string, object?>(), cancellationToken);
    }
    private sealed class QualificationProgress<T>(Action<T> callback) : IProgress<T> { public void Report(T value) => callback(value); }
    private static void TestQualificationOperation()
    {
        var services = OperationServices(); var station = OperationStation(services, 0, 1);
        var rule = ConfigureQualification(station, new(nameof(ResultItem.Ith)), 3, 65);
        ConfigureQualification(station, new(nameof(ResultItem.Iop)), 0, 1).IsEnabled = false;
        ConfigureGradeRule(station, new(nameof(ResultItem.Iop)), 0).IsEnabled = false;
        station.FlowConfiguration!.Nodes.Single(n => n.GetActionId() == "builtin.osa").Script = """
            var d = Context.GetData<BarChip.Flow.OperationRunData>();
            d.RecordSpectrum(new double[] { 970, 971 }, new double[] { -30, -20 });
            d.Result.Ith = d.ChipNumber == 1 ? 65 : 66;
            """;
        var measurements = new List<OperationChipMeasurement>();
        var runner = new OperationExecutionService(services).CreateRunner(station, new(), new QualificationProgress<FlowNodeRunProgress>(_ => { }),
            NullFlowLogger.Instance, new QualificationProgress<OperationChipMeasurement>(measurements.Add), default);
        rule.Max = 999;
        var data = new OperationRunData(station.Id, Guid.NewGuid(), "Bar", 1, 2, OperationExecutionService.SpectralPoints(station));
        var result = runner.RunAsync(data).GetAwaiter().GetResult();
        Assert(result.State == FlowExecutionState.Completed && measurements.Count == 2, result.Error?.ToString() ?? "流程未完成。");
        Assert(measurements[0].Passed == true && measurements[1].Passed == false && measurements[1].Qualification!.Items[0].Max == 65,
            "正常测试未自动判定或运行计划未冻结。");
        Assert(measurements.All(m => m.Qualification!.Items.Count == 1 && m.Grades.Count == 0),
            "生产流程自动收尾仍对未勾选的缺测行进行判断或分档。");
        // 显式判定 Action 与自动收尾必须使用同一次运行的配置，不能读取后续改动。
        rule.Min = 3; rule.Max = 65;
        var graph = station.FlowConfiguration;
        var end = graph.Nodes.Single(n => n.Kind == FlowNodeKind.End);
        var previous = graph.Connections.Single(e => e.TargetId == end.Id);
        var gradeNode = services.Catalog.Find("builtin.grade")!.CreateNode(0, 0); graph.Nodes.Add(gradeNode);
        graph.Connections.Remove(previous);
        graph.Connections.Add(new() { SourceId = previous.SourceId, TargetId = gradeNode.Id });
        graph.Connections.Add(new() { SourceId = gradeNode.Id, TargetId = end.Id });
        measurements.Clear();
        runner = new OperationExecutionService(services).CreateRunner(station, new(), new QualificationProgress<FlowNodeRunProgress>(_ => { }),
            NullFlowLogger.Instance, new QualificationProgress<OperationChipMeasurement>(measurements.Add), default);
        rule.Min = 66; rule.Max = 100;
        result = runner.RunAsync(new OperationRunData(station.Id, Guid.NewGuid(), "Bar", 1, 1, OperationExecutionService.SpectralPoints(station))).GetAwaiter().GetResult();
        Assert(result.State == FlowExecutionState.Completed && measurements.Single().Passed == true,
            "显式判定 Action 读取了构建流程之后修改的原配置。");
    }
    private static void TestQualificationNavigation()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path); context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context); bootstrapper.Run(); var manager = bootstrapper.Manager;
            var root = new ContentControl(); Prism.Regions.RegionManager.SetRegionManager(root, manager);
            Prism.Regions.RegionManager.SetRegionName(root, BarChip.View.Constant.RegionConstant.MainRegion);
            using var host = ThemeHost(root); var notifications = new StackPanel(); HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
            try
            {
                Request(manager, BarChip.View.Constant.RegionConstant.MainRegion, nameof(TestSettingView)); Layout(root);
                var setting = (TestSettingViewModel)((TestSettingView)ActiveView(manager, BarChip.View.Constant.RegionConstant.MainRegion)).DataContext;
                Complete(() => setting.LoadedCommand.ExecuteAsync(null), root);
                var station = setting.AddStation(new() { Description = "合格条件工位" }); Layout(root);
                var container = (ConditionBaseViewModel)((ConditionBaseView)ActiveView(manager, BarChip.View.Constant.RegionConstant.TestSettingContentRegion)).DataContext;
                container.CurrentPage = container.Items.Single(i => i.NavigateView == nameof(QualificationView)); Layout(root);
                var view = (QualificationView)ActiveView(manager, BarChip.View.Constant.RegionConstant.ConditionRegion);
                var page = (QualificationViewModel)view.DataContext;
                Assert(page.Station == station, "合格页导航未传入工位。");
                Complete(setting.SaveParametersAsync, root); Assert(!setting.HasStationChanges, "保存未清除修改标记。");
                page.Properties.First().IsEnabled = true;
                Assert(page.Rules.Count == 0 && setting.HasStationChanges, "左侧可选列表修改未独立记录。");
                page.Liv.AddRuleCommand.Execute(null); Layout(root);
                var saved = File.ReadAllText(path); Complete(setting.SaveParametersAsync, root);
                Assert(setting.HasStationChanges && File.ReadAllText(path) == saved, "空白行未阻止统一保存。");
                var rule = page.Rules.Single(); rule.SelectedMetric = page.Liv.AvailableMetrics.Single();
                PlotLayout(root, 1366, 900);
                var inputs = Descendants<TextBox>(view).Where(t => ReferenceEquals(t.DataContext, rule)).ToArray();
                TypeClassificationInput(inputs[0], "3"); TypeClassificationInput(inputs[1], "65");
                Complete(setting.SaveParametersAsync, root); Assert(!setting.HasStationChanges, "有效合格条件保存失败。");
                var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
                Assert(restored.Condition!.StationConditions[0].Qualification.Rules[0].Max == 65, "嵌套合格页配置未持久化。");
                var output = Environment.GetEnvironmentVariable("BAR_QUALIFICATION_PREVIEW_DIR");
                if (!string.IsNullOrEmpty(output)) { Directory.CreateDirectory(output); PlotLayout(root, 1366, 900); RenderOperation(root, Path.Combine(output, "in-test-settings.png")); }
            }
            finally
            {
                HandyControl.Controls.Growl.SetToken(notifications, null); host.RootVisual = null;
                Prism.Regions.RegionManager.SetRegionManager(root, null); Prism.Ioc.ContainerLocator.ResetContainer();
            }
        });
    }
    private static void TestQualificationModelCopy()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-qualification-model-" + Guid.NewGuid().ToString("N"));
        try
        {
            var legacy = Path.Combine(folder, "legacy"); Directory.CreateDirectory(legacy);
            var condition = new ProcessCondition(); var station = new StationCondition(); condition.StationConditions.Add(station); condition.NormalizeStations();
            ConfigureQualification(station, new(nameof(ResultItem.Ith)), 3, 65);
            File.WriteAllText(Path.Combine(legacy, "Param"), JsonConvert.SerializeObject(condition));
            var store = new BarChip.View.Store.TestModelStore(Path.Combine(folder, "models"), legacy);
            var initial = store.InitializeAsync().GetAwaiter().GetResult();
            var copied = store.CreateAsync("合格条件复制", "QC-COPY", initial.Info.Id, BarChip.View.Store.ModelCopyModule.Qualification).GetAwaiter().GetResult();
            var copy = copied.Condition.StationConditions.Single();
            Assert(copy.Id != station.Id && copy.Qualification.Rules.Single().Min == 3
                && copy.Qualification.EnabledMetricKeys.Single() == nameof(ResultItem.Ith) && copy.Classification.Rules.Count == 0,
                "合格条件复制没有包含工位，或混入分档规则。");
            copy.Qualification.Rules[0].Min = 20;
            Assert(initial.Condition.StationConditions[0].Qualification.Rules[0].Min == 3, "复制配置共享了引用。");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    private static void TestQualificationView()
    {
        WithParameterFile(path =>
        {
            var context = CreateContext(); var page = QualificationPage(context); var view = new QualificationView { DataContext = page }; using var host = ThemeHost(view);
            var trace = PresentationTraceSources.DataBindingSource; var old = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                var theme = new ThemeService(path); Complete(theme.InitializeAsync, view);
                var ith = page.Properties.First();
                var osaLeaf = page.Properties.First(p => p.Definition!.Target.PointId is not null);
                osaLeaf.IsEnabled = true; page.Osa.AddRuleCommand.Execute(null);
                page.Osa.Rules[0].SelectedMetric = osaLeaf; page.Osa.Rules[0].Min = "970"; page.Osa.Rules[0].Max = "980";
                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), view); PlotLayout(view, 1366, 900);
                    var check = Descendants<CheckBox>(view).Single(c => ReferenceEquals(c.DataContext, ith)); check.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                    if (page.Liv.Rules.Count == 0)
                    {
                        Assert(page.Liv.Rules.Count == 0, "勾选属性自动新增判断行。");
                        var add = Descendants<Button>(view).Single(b => ReferenceEquals(b.Command, page.Liv.AddRuleCommand));
                        ((IInvokeProvider)new ButtonAutomationPeer(add)).Invoke(); PlotLayout(view, 1366, 900);
                    }
                    var row = page.Liv.Rules[0]; var combo = Descendants<ComboBox>(view).Single(c => ReferenceEquals(c.DataContext, row));
                    Assert(combo.Items.Count == 1, "实际下拉没有按左侧过滤。");
                    combo.SetCurrentValue(Selector.SelectedItemProperty, ith); PlotLayout(view, 1366, 900);
                    var inputs = Descendants<TextBox>(view).Where(t => ReferenceEquals(t.DataContext, row)).ToArray();
                    TypeClassificationInput(inputs[0], "3"); TypeClassificationInput(inputs[1], "65");
                    Assert(row.Model.Min == 3 && row.Model.Max == 65, "实际输入未回写。");
                    ith.IsEnabled = false; PlotLayout(view, 1366, 900);
                    Assert(combo.Items.Count == 0 && row.Model.Target == ith.Definition!.Target && !inputs[0].IsEnabled && row.Min == "3", "失效下拉丢失引用或仍可编辑范围。");
                    ith.IsEnabled = true; PlotLayout(view, 1366, 900);
                    Assert(combo.SelectedItem == ith && inputs[0].IsEnabled, "恢复属性未恢复选择。");
                    foreach (var width in new[] { 1366, 950 })
                    {
                        PlotLayout(view, width, 900);
                        var liv = (ContentControl)view.FindName("LivPanel"); var osa = (ContentControl)view.FindName("OsaPanel");
                        Assert(width >= 1040 ? Grid.GetColumn(osa) == 2 : Grid.GetRow(osa) == 2, "双栏/窄窗口布局未切换。");
                        var output = Environment.GetEnvironmentVariable("BAR_QUALIFICATION_PREVIEW_DIR");
                        if (!string.IsNullOrEmpty(output)) { Directory.CreateDirectory(output); RenderOperation(view, Path.Combine(output, $"{mode}-{width}.png")); }
                        Assert(inputs.All(t => t.ActualWidth >= 50 && t.BorderThickness == new Thickness(0)), "范围输入被挤压或出现描边。");
                    }
                }
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(15)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = old; }
        });
    }
}
