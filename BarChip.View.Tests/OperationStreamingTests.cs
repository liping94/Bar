using System.Windows;
using BarChip.Flow;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using ScottPlot.Plottables;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestOperationStreamingBuffers()
    {
        var data = new OperationRunData(Guid.NewGuid(), Guid.NewGuid(), "Bar", 1, 2, []);
        AssertThrows<InvalidOperationException>(() => data.AppendIrvrPoint("irvr", 0, .01));
        long version = -1;
        Assert(data.CaptureCurveUpdate(ref version) is null, "未开始 Chip 不应产生预览。");
        data.BeginChip(1);
        Assert(data.CaptureCurveUpdate(ref version)!.Curves.Count == 0, "开始 Chip 应发布空曲线。");
        data.AppendIrvrPoint("irvr", 0, .01);
        var early = data.CaptureCurveUpdate(ref version)!;
        Assert(data.CaptureCurveUpdate(ref version) is null, "数据不变不应重复复制快照。");
        for (var i = 1; i < 1000; i++) data.AppendIrvrPoint("irvr", i / 100d, i / 1000d);
        Assert(early.Curves["irvr"][0].X.Length == 1, "已发布数组被追加过程修改。");
        data.AppendCurvePoint("irvr", "temperature", 0, 25, "温度");
        data.AppendIrvrPoint("irvr:second", 5, 2);
        var final = data.Capture();
        Assert(final.Curves["irvr"][0].X.Length == 1000 && final.Curves["irvr"][1].SourceKey == "temperature"
            && final.Curves["irvr:second"][0].X.SequenceEqual(new[] { 5d }), "追加发生覆盖或跨图/跨 Series 混入。");
        final.Curves["irvr"][0].X[0] = -999;
        Assert(data.Capture().Curves["irvr"][0].X[0] == 0, "快照数组与采集缓存共享引用。");
        AssertThrows<ArgumentException>(() => data.AppendIrvrPoint("irvr", double.NaN, 1));
        AssertThrows<ArgumentException>(() => data.AppendCurvePoint("irvr", " ", 1, 1));
        AssertThrows<ArgumentNullException>(() => data.AppendCurvePoint("irvr", null!, 1, 1));
        AssertThrows<ArgumentException>(() => data.AppendCurvePoints("irvr", OperationCurveSources.ReverseCurrent, [1, 2], [1]));
        AssertThrows<ArgumentException>(() => data.AppendCurvePoints("irvr", OperationCurveSources.ReverseCurrent, [1, 2], [1, double.PositiveInfinity]));
        Assert(data.Capture().Curves["irvr"][0].X.Length == 1000, "非法批次部分写入了曲线。");

        double[] x = [2, 3], y = [.2, .3];
        data.RecordIrvr("irvr", x, y); x[0] = 99;
        data.AppendIrvrPoint("irvr", 4, .4);
        data.AppendCurvePoints("irvr", OperationCurveSources.ReverseCurrent, [5, 6], [.5, .6]);
        Assert(data.Capture().Curves["irvr"][0].X.SequenceEqual(new double[] { 2, 3, 4, 5, 6 }), "整条替换后追加失效或引用外部数组。");
        AssertThrows<ArgumentException>(() => data.RecordCurves("irvr", [new("bad", [1], [double.NaN])]));
        Assert(data.Capture().Curves["irvr"][0].X.Length == 5, "替换失败破坏了原数据。");
        data.ClearCurve("irvr");
        Assert(!data.HasCurve("irvr") && data.HasCurve("irvr:second"), "单图清空影响其它图。");
        data.BeginChip(2);
        var cleared = data.CaptureCurveUpdate(ref version)!;
        Assert(cleared.ChipNumber == 2 && cleared.Curves.Count == 0, "下一颗 Chip 未发布清空快照。");

        // 模拟采集线程写入、显示线程读取，验证点对始终完整且只在刷新时复制。
        var writer = Task.Run(() => { for (var i = 0; i < 20000; i++) data.AppendIrvrPoint("irvr", i, -i); });
        while (!writer.IsCompleted)
        {
            var update = data.CaptureCurveUpdate(ref version);
            if (update?.Curves.TryGetValue("irvr", out var curves) == true)
                Assert(curves[0].X.Length == curves[0].Y.Length && curves[0].X.Zip(curves[0].Y).All(p => p.First == -p.Second), "并发快照丢失点对。");
            Thread.Yield();
        }
        writer.GetAwaiter().GetResult();
        Assert(data.Capture().Curves["irvr"][0].X.Length == 20000, "高速追加丢点。");
    }

    private static void TestOperationStreamingView()
    {
        WithPlotFile(path =>
        {
            var services = OperationServices();
            var graph = FlowConfiguration.CreateEmpty();
            graph.Nodes[0].Mode = graph.Nodes[1].Mode = FlowExecutionMode.Script;
            graph.Nodes[0].Script = graph.Nodes[1].Script = "Context.Log(\"IRVR boundary\");";
            var node = services.Catalog.Find("builtin.irvr")!.CreateNode(0, 0);
            graph.Nodes.Add(node);
            graph.Connections.Add(new() { SourceId = graph.Nodes[0].Id, TargetId = node.Id });
            graph.Connections.Add(new() { SourceId = node.Id, TargetId = graph.Nodes[1].Id });
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { ChipsPerBar = 2, SlotsPerColumn = 3, MagazineColumns = 1 };
            context.Condition.StationConditions.Add(new StationCondition
                { Id = Guid.NewGuid(), Info = new() { Description = "IRVR 流式验证" }, FlowConfiguration = graph });
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            var view = new OperationView { DataContext = page };
            using var host = ThemeHost(view);
            TrialTask(view, async () =>
            {
                await page.LoadedCommand.ExecuteAsync(null);
                var draft = PlotTestFixtures.Create("IRVR_LIVE", "IRVR 实时", "IRVR") with { ActionIds = ["builtin.irvr"] };
                draft.Axes[1] = draft.Axes[1] with { TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove };
                var config = await TestPlotStore(context).SaveAsync(draft);
                var station = page.Stations.Single(); var chart = station.Charts.Single();
                chart.PlotConfigId = config.ConfigId;
                page.SelectedStation = station;
                page.SlotInput = "1"; page.SpecifySlotsCommand.Execute(null);
                var run = page.StartCommand.ExecuteAsync(null);
                try
                {
                    await AwaitTrial(() => chart.HasData);
                    page.PauseCommand.Execute(null);
                    await Task.Delay(250);
                    var count = chart.Series[0].X.Length;
                    Assert(count > 1 && count < 1000 && page.RecordCount == 0 && station.Progress == 0,
                        "实时曲线应在完成记录之前显示，且不提前增加完成进度。");
                    PlotLayout(view, 1920, 1080);
                    var plot = Descendants<OperationPlot>(view).Single(p => p.IsVisible && ReferenceEquals(p.DataContext, chart));
                    Assert(plot.ConfiguredAxes is not null && plot.ErrorText.Length == 0
                        && plot.PlotControl!.Plot.GetPlottables<Scatter>().Count() == 1, "采集中未按 IRVR 配置绘制实际 ScottPlot。");
                    Assert(plot.HorizontalTitles.Count == 1, "实时图未渲染横排标题。");
                    await Task.Delay(180);
                    Assert(chart.Series[0].X.Length == count && page.RecordCount == 0, "暂停后仍追加数据或创建记录。");
                    page.ResumeCommand.Execute(null);
                    await AwaitTrial(() => page.RecordCount == 1 && chart.Series.Count > 0 && chart.Series[0].X.Length < 1000);
                    page.PauseCommand.Execute(null); await Task.Delay(200);
                    var history = page.Results.Single();
                    Assert(history.Measurement.Curves[chart.Key][0].X.Length == 1000 && chart.Series[0].X.Length < 1000,
                        "完成快照丢点或下一颗 Chip 累积了上一颗数据。");
                    page.SelectedResult = history; page.DetailTab = 1;
                    Assert(page.Charts.Single().HistoricalConfiguration?.ConfigId == config.ConfigId && page.Charts.Single().PlotConfigId == config.ConfigId,
                        "历史丢失了 IRVR 配置关联。");
                    PlotLayout(view, 1920, 1080);
                    var historicalPlot = Descendants<OperationPlot>(view).Single(p => p.IsVisible && p.PlotControl is not null);
                    Assert(historicalPlot.HorizontalTitles.Count == 1, "历史图未恢复横排标题快照。");
                    var historicalSeries = page.Charts.Single().Series;
                    page.ResumeCommand.Execute(null); await Task.Delay(300);
                    Assert(ReferenceEquals(page.Charts.Single().Series, historicalSeries) && historicalSeries[0].X.Length == 1000,
                        "正在浏览的历史数据被实时预览覆盖。");
                    page.PinStationCommand.Execute(station); page.ComparisonKind = config.ConfigId; page.DetailTab = 2;
                    await Task.Delay(180);
                    Assert(page.Charts.Single().Series[0].X.Length == chart.Series[0].X.Length, "IRVR 对比页没有跟随实时数据。");
                    await run;
                    Assert(page.Message == "" && page.RecordCount == 2
                        && page.Results.All(r => r.Measurement.Curves[chart.Key][0].X.Length == 1000), "最终记录点数不完整：" + page.Message);

                    page.DetailTab = 0; page.SlotInput = "2"; page.SpecifySlotsCommand.Execute(null);
                    run = page.StartCommand.ExecuteAsync(null);
                    await AwaitTrial(() => chart.HasData && chart.Series[0].X.Length < 1000);
                    page.StopCommand.Execute(null); await run;
                    var stoppedSeries = chart.Series;
                    await Task.Delay(250);
                    Assert(page.RecordCount == 2 && ReferenceEquals(chart.Series, stoppedSeries)
                        && page.Bars[1].State == OperationState.Interrupted, "停止后仍发布预览或把未完成数据写入正式记录。");

                    page.SlotInput = "3"; page.SpecifySlotsCommand.Execute(null);
                    run = page.StartCommand.ExecuteAsync(null);
                    await AwaitTrial(() => chart.HasData && !ReferenceEquals(chart.Series, stoppedSeries));
                    Assert(chart.Series[0].X[0] == 0 && chart.Series[0].X.Length < 1000, "新 Bar 混入旧任务点或滞留回调。");
                    await run;
                    Assert(page.RecordCount == 4 && page.Results.All(r => r.Measurement.Curves[chart.Key][0].X.Length == 1000),
                        "重新运行后的最终结果错误。");
                }
                finally
                {
                    if (page.IsBusy) page.StopCommand.Execute(null);
                    await run;
                }
            });
        });
    }
}
