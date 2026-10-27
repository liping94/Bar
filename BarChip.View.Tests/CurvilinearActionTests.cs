using System.IO;
using System.Windows.Controls;
using BarChip.Flow;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using FlowEngine;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestCurvilinearActionSources()
    {
        WithPlotFile(path =>
        {
            var root = new Grid();
            var context = new AppContext(path);
            bool savedOtherConfig = false;
            Complete(async () => savedOtherConfig = await context.SaveAsync(), root);
            Assert(savedOtherConfig, "隔离测试的普通参数配置未写入。");
            var originalParam = File.ReadAllText(path);
            foreach (var version in new[] { 1, 2 })
            {
                File.WriteAllText(path + "-plot-types", "{\"Version\":" + version + ",\"Types\":[{\"ConfigId\":\"LEGACY\"}],\"UsageBindings\":{\"LIV\":\"LEGACY\"}}");
                var store = new PlotTypeConfigurationService(path + "-plot-types");
                Complete(store.InitializeAsync, root);
                var reset = JsonConvert.DeserializeObject<PlotTypeLibrary>(File.ReadAllText(path + "-plot-types"))!;
                Assert(store.GetAll().Count == 0 && reset.Version == 3 && reset.Types.Length == 0, "旧版本必须清空并持久化为 Version 3。");
                Assert(File.ReadAllText(path) == originalParam && !File.Exists(path + "-plot-types.bak"), "重置不能改变其它配置或创建备份。");
            }
            PlotTypeDefinition? userType = null;
            Complete(async () => userType = await TestPlotStore(context).SaveAsync(PlotTestFixtures.Create("CUSTOM", "自定义", "LIV") with { ActionIds = ["builtin.liv"] }), root);
            var persisted = new StationPlotConfigurationStore(path + "-plot-types"); Complete(() => persisted.InitializeAsync(context.Condition!.StationConditions.Select(s => s.Id)), root);
            var restored = new PlotTypeConfigurationService(persisted.Read(context.Condition!.StationConditions[0].Id), _ => Task.CompletedTask);
            Assert(restored.FindForAction("builtin.liv")?.ConfigId == userType!.ConfigId, "重启再次清空了 Version 3。");
            var import = new PlotTypeLibrary { Types = [PlotTestFixtures.Create("IMPORTED", "导入", "IRVR") with { Revision = 1, ActionIds = ["custom.unloaded"], ComparisonEnabled = false }] };
            Complete(() => TestPlotStore(context).ImportAsync(import), root);
            Assert(TestPlotStore(context).FindForAction("custom.unloaded")?.ComparisonEnabled == false, "导入丢失关联。");
            AssertThrows<ArgumentException>(() => Complete(() => TestPlotStore(context).ImportAsync(import), root));
            foreach (var version in new[] { 1, 2, 4 })
                AssertThrows<ArgumentException>(() => Complete(() => TestPlotStore(context).ImportAsync(import with { Version = version }), root));
            Assert(TestPlotStore(context).GetAll().Count == 2, "导入冲突破坏已有库。");
            var catalog = new ActionCatalog(typeof(ConfiguredChartAction).Assembly);
            var page = CreateCurveEditor(context, new FlowEditorServices(catalog, new CSharpScriptService()));
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            CreatePlotDraft(page, "IRVR"); page.PickActionsCommand.Execute(null);
            page.ActionSearch = "test.configured-chart";
            Assert(page.ActionChoiceView.Cast<PlotActionChoice>().Single().Id == "test.configured-chart", "已有特性 Key 未自动发现。");
            page.ActionChoices.Single(a => a.Id == "test.configured-chart").IsAssociated = true;
            Assert(page.AssociatedActions.Single().Id == "test.configured-chart", "来源摘要包含未关联 Action。");
            Assert(!page.ActionChoices.Single(a => a.Id == "builtin.liv").IsEnabled, "冲突来源仍可关联。");
            page.CloseActionPickerCommand.Execute(null); Complete(() => page.SaveCommand.ExecuteAsync(null), root);
            page.CopyTypeCommand.Execute(null); page.ConfirmTypeCommand.Execute(null);
            Assert(page.SelectedType!.ActionIds.Count == 0 && page.SelectedType.Series.Count == 1, "复制应保留样式并清除关联。");
            page.ConfirmDiscardCommand.Execute(null);
            var station = new StationCondition { FlowConfiguration = new() { Nodes = [new() { ActionId = "builtin.liv" }, new() { ActionId = "builtin.delay" }, new() { ActionId = "test.configured-chart" }] } };
            Assert(OperationChartInstances.Create(station, TestPlotStore(context).GetAll(), catalog).Count == 2, "未关联延时不应生成图表。");
            Complete(() => TestPlotStore(context).SaveAsync(TestPlotStore(context).Find(userType!.ConfigId)! with { ActionIds = [] }), root);
            Assert(OperationChartInstances.Create(station, TestPlotStore(context).GetAll(), catalog).Count == 1, "解除来源仍生成实例。");
            var persistedAgain = new StationPlotConfigurationStore(path + "-plot-types"); Complete(() => persistedAgain.InitializeAsync(context.Condition!.StationConditions.Select(s => s.Id)), root);
            var twice = new PlotTypeConfigurationService(persistedAgain.Read(context.Condition!.StationConditions[0].Id), _ => Task.CompletedTask);
            Assert(twice.FindForAction("builtin.liv") is null && twice.GetAll().Count == 3, "重启恢复了旧关联或清空了新类型。");
        });
    }
    private static void TestCurvilinearActionExecution()
    {
        WithPlotFile(path =>
        {
            var root = new Grid(); var catalog = new ActionCatalog(typeof(ConfiguredChartAction).Assembly);
            var services = new FlowEditorServices(catalog, new CSharpScriptService(), type => (IFlowAction)Activator.CreateInstance(type)!);
            var graph = FlowConfiguration.CreateEmpty();
            graph.Nodes[0].Mode = graph.Nodes[1].Mode = FlowExecutionMode.Script;
            graph.Nodes[0].Script = graph.Nodes[1].Script = "Context.Log(\"boundary\");";
            var first = catalog.Find("builtin.liv")!.CreateNode(0, 0); first.Parameters["ActionTimes"] = "3";
            var second = catalog.Find("builtin.liv")!.CreateNode(0, 0);
            foreach (var node in new[] { first, second })
            {
                node.Mode = FlowExecutionMode.Script;
                node.Script = "var data = Context.GetData<BarChip.Flow.OperationRunData>(); data.RecordLiv(new double[] { 1, 2 }, new double[] { data.ScanNumber, data.ScanNumber + 1 }, new double[] { 1.1, 1.2 });";
            }
            var custom = catalog.Find("test.configured-chart")!.CreateNode(0, 0);
            graph.Nodes.Add(first); graph.Nodes.Add(second); graph.Nodes.Add(custom);
            var ordered = new[] { graph.Nodes[0], first, second, custom, graph.Nodes[1] };
            for (var i = 1; i < ordered.Length; i++) graph.Connections.Add(new() { SourceId = ordered[i - 1].Id, TargetId = ordered[i].Id });
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { ChipsPerBar = 1, SlotsPerColumn = 1, MagazineColumns = 1 };
            context.Condition.StationConditions.Add(new() { Info = new() { Description = "重复采集" }, FlowConfiguration = graph });
            TestPlotStore(context).ActionCatalog = catalog;
            Complete(() => TestPlotStore(context).SaveAsync(PlotTestFixtures.Create("LIV", "LIV", "LIV") with { ActionIds = ["builtin.liv"] }), root);
            Complete(() => TestPlotStore(context).SaveAsync(PlotTestFixtures.Create("CUSTOM", "自定义", "IRVR") with { ActionIds = ["test.configured-chart"] }), root);
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            TrialTask(root, async () =>
            {
                await page.LoadedCommand.ExecuteAsync(null);
                Assert(page.Charts.Count == 5 && page.Charts.Select(c => c.Key).Distinct().Count() == 5, "多个节点及扫描次数没有生成 5 张独立图表。");
                page.SelectAllCommand.Execute(null); await page.StartCommand.ExecuteAsync(null);
                Assert(page.Message == "" && page.RecordCount == 1, "执行失败：" + page.Message);
                var record = page.Results.Single();
                Assert(record.Measurement.Curves.Count == 5 && record.Charts.All(c => record.Measurement.Curves.ContainsKey(c.Key)), "执行器和首页使用的实例 Key 不一致。");
                for (var scan = 1; scan <= 3; scan++)
                    Assert(record.Measurement.Curves[OperationChartIdentity.Create("builtin.liv", first.Id, scan)][0].Y[0] == scan, "重复扫描发生覆盖。");
                Assert(record.Measurement.Curves[OperationChartIdentity.Create("test.configured-chart", custom.Id)][0].Y[0] == 42, "自定义 Action 通用入口未出图。");
                var saved = TestPlotStore(context).Find("CUSTOM")!;
                await TestPlotStore(context).SaveAsync(saved with { Series = [saved.Series[0] with { Width = 7 }] });
                page.SelectedResult = record; page.DetailTab = 1;
                Assert(page.Charts.Single(c => c.PlotConfigId == "CUSTOM").HistoricalConfiguration!.Series[0].Width == 2, "修改类型污染了历史配置快照。");
                await TestPlotStore(context).SaveAsync(TestPlotStore(context).Find("CUSTOM")! with { ComparisonEnabled = false });
                Assert(!page.ComparisonKinds.Contains("CUSTOM"), "对比选项未遵守配置开关。");
            });
        });
    }
}

[FlowAction("test.configured-chart", "配置化曲线测试")]
public sealed class ConfiguredChartAction : IFlowAction
{
    public string Name => "配置化曲线测试";
    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        context.GetData<OperationRunData>().AppendCurrentCurvePoint(OperationCurveSources.ReverseCurrent, 1, 42);
        return Task.CompletedTask;
    }
}
