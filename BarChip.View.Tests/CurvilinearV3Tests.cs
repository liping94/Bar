using System.IO;
using System.Windows.Controls;
using System.Windows.Interop;
using BarChip.Flow;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using ScottPlot;
using ScottPlot.Plottables;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestCurvilinearV3Identity()
    {
        WithPlotFile(path =>
        {
            var root = new Grid();
            var page = CreateCurveEditor(new AppContext(path));
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            CreatePlotDraft(page, "EMPTY");
            var id = page.SelectedType!.ConfigId;
            Assert(page.SelectedType.Axes.Count == 0 && page.SelectedType.Series.Count == 0, "新建必须完全空白。");
            Complete(() => page.SaveCommand.ExecuteAsync(null), root);
            page.RenameTypeCommand.Execute(null); page.TypeName = "新的显示名称"; page.ConfirmTypeCommand.Execute(null);
            Complete(() => page.SaveCommand.ExecuteAsync(null), root);
            Assert(page.SelectedType.ConfigId == id, "重命名改变内部身份。");
            CreatePlotDraft(page, "EMPTY");
            Assert(page.SelectedType!.ConfigId != id, "生成了重复身份。");
            Complete(() => page.SaveCommand.ExecuteAsync(null), root);
            var stations = new StationPlotConfigurationStore(path + "-plot-types"); Complete(() => stations.InitializeAsync([page.Station!.Id]), root);
            var restored = new PlotTypeConfigurationService(stations.Read(page.Station!.Id), library => stations.SaveAsync(page.Station.Id, library));
            Assert(restored.GetAll().Count == 2 && restored.Find(id)?.Name == "新的显示名称", "重启丢失身份或清空新版库。");
            Assert(restored.GetAll().All(type => type.Axes.Length == 0 && type.Series.Length == 0), "保存后填充了默认模板。");

            File.WriteAllText(path + "-plot-types", "{\"Version\":2,\"Types\":[{\"ConfigId\":\"OLD\"}]}");
            var upgrading = new PlotTypeConfigurationService(path + "-plot-types");
            using (var locked = new FileStream(path + "-plot-types", FileMode.Open, FileAccess.Read, FileShare.Read))
                AssertThrows<IOException>(() => Complete(upgrading.InitializeAsync, root));
            Assert(File.ReadAllText(path + "-plot-types").Contains("OLD"), "升级保存失败破坏了文件。");
            Complete(upgrading.InitializeAsync, root);
            Assert(upgrading.GetAll().Count == 0 && Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path + "-plot-types")).Value<int>("Version") == 3, "升级失败后不能重试。");
        });
    }

    private static void TestCurvilinearV3SharedX()
    {
        var run = new OperationRunData(Guid.NewGuid(), Guid.NewGuid(), "测试", 1, 1, []);
        run.BeginChip(1); run.BeginAction("builtin.multichannel", Guid.NewGuid());
        double[] x = [0, 1, 2], power = [10, 20, 30];
        run.RecordCurrentCurves(x, [new("power", power), new("voltage", [1, 2, 3]), new("temperature", [30, 31, 32])]);
        var key = run.CurrentChartKey;
        x[0] = power[0] = 999;
        var frozen = run.Capture();
        Assert(frozen.Curves[key].Count == 3 && frozen.Curves[key][0].X[0] == 0 && frozen.Curves[key][0].Y[0] == 10, "提交数组未隔离。");
        run.AppendCurrentCurvePoints([3, 4], [new("temperature", [33, 34]), new("power", [40, 50]), new("voltage", [4, 5])]);
        foreach (var source in new[] { "power", "voltage", "temperature" }) run.AppendCurrentCurvePoint(source, 5, 60);
        var updated = run.Capture().Curves[key];
        Assert(updated.All(series => series.X.SequenceEqual(new double[] { 0, 1, 2, 3, 4, 5 })), "多列追加或逐点追加错位。");
        Assert(updated.Single(series => series.SourceKey == "power").Y[3] == 40 && frozen.Curves[key][0].X.Length == 3, "按键匹配或历史快照被污染。");
        void Reject(Action operation, string message)
        {
            try { operation(); throw new Exception("应拒绝无效数据。"); }
            catch (ArgumentException ex) { Assert(ex.Message.Contains(message), "错误不明确：" + ex.Message); }
            Assert(run.Capture().Curves[key].All(series => series.X.Length == 6), "批量校验失败导致部分提交。");
        }
        Reject(() => run.AppendCurrentCurvePoints([6], [new("power", [1]), new("power", [2])]), "重复");
        Reject(() => run.RecordCurrentCurves([6], [new("", [1])]), "SourceKey");
        Reject(() => run.AppendCurrentCurvePoints([6], [new("power", [1]), new("voltage", [1, 2])]), "长度");
        Reject(() => run.AppendCurrentCurvePoints([6], [new("power", [1]), new("temperature", [double.NaN])]), "有限");
        Reject(() => run.RecordCurrentCurves([double.PositiveInfinity], [new("power", [1])]), "有限");
        Reject(() => run.AppendCurrentCurvePoints([6], [new("power", [1]), new("voltage", [1]) { Name = "冲突" }]), "voltage");
        Reject(() => run.RecordCurrentCurves([new OperationCurveSeries("无键", [1], [1])]), "SourceKey");
    }

    private static PlotTypeDefinition ThreeChannelPlot() => new()
    {
        ConfigId = "TEST", Name = "单 X 三列 Y", Title = "单 X 三列 Y", ShowTitle = true,
        Axes = [
            new() { Id = "x", Title = "电流 (mA)" },
            new() { Id = "power", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Left, Title = "光功率 (mW)", Color = "#398C75", TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove },
            new() { Id = "voltage", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Right, Title = "电压 (V)", Color = "#BB7C28", TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove },
            new() { Id = "temperature", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Left, Title = "温度 (℃)", Color = "#8471C7", TitleDisplay = PlotAxisTitleDisplay.HorizontalAbove }
        ],
        Series = [
            new() { Id = "s1", Name = "光功率", SourceKey = "power", XAxisId = "x", YAxisId = "power", Color = "#398C75" },
            new() { Id = "s2", Name = "电压", SourceKey = "voltage", XAxisId = "x", YAxisId = "voltage", Color = "#BB7C28" },
            new() { Id = "s3", Name = "温度", SourceKey = "temperature", XAxisId = "x", YAxisId = "temperature", Color = "#8471C7" }
        ]
    };

    private static void TestCurvilinearV3Titles()
    {
        WithPlotFile(path =>
        {
            var root = new Grid(); var store = new PlotTypeConfigurationService(path + "-plot-types");
            var configuration = ThreeChannelPlot();
            Complete(() => store.SaveAsync(configuration), root);
            var restored = new PlotTypeConfigurationService(path + "-plot-types"); Complete(restored.InitializeAsync, root);
            configuration = restored.Find("TEST")!;
            Assert(configuration.Axes.Skip(1).All(axis => axis.TitleDisplay == PlotAxisTitleDisplay.HorizontalAbove), "标题布局未持久化。");
            using var plot = new Plot(); var renderer = new ConfiguredPlotRenderer();
            OperationCurveSeries[] data = [
                new("温度", [0, 1, 2], [30, 32, 35]) { SourceKey = "temperature" },
                new("功率", [0, 1, 2], [10, 20, 30]) { SourceKey = "power" },
                new("电压", [0, 1, 2], [1, 2, 3]) { SourceKey = "voltage" }
            ];
            var imageDirectory = Environment.GetEnvironmentVariable("BAR_PLOT_PREVIEW_DIR") ?? Path.Combine(Path.GetTempPath(), "BarChip-plot-v3");
            Directory.CreateDirectory(imageDirectory);
            void Render(PlotTypeDefinition config, string name, bool dark = false, int width = 820)
            {
                renderer.Draw(plot, config, data, dark ? Color.FromHex("202128") : Colors.White,
                    dark ? Colors.White : Colors.Black, true, true);
                plot.SavePng(Path.Combine(imageDirectory, name + ".png"), width, 440);
                var rectangles = renderer.HorizontalTitles.Select(entry => entry.Label.LastRenderPixelRect).ToArray();
                foreach (var rect in rectangles)
                    Assert(rect.Left >= 0 && rect.Right <= width && rect.Top >= 0 && rect.Bottom <= plot.RenderManager.LastRender.DataRect.Top,
                        $"标题没有完整显示在绘图区上方：{rect}，绘图区 {plot.RenderManager.LastRender.DataRect}");
                Assert(rectangles.All(rect => Math.Abs(rect.Top - rectangles[0].Top) < .1), "上方 Y 轴标题必须在同一水平线上。");
                for (var i = 0; i < rectangles.Length; i++)
                    for (var j = i + 1; j < rectangles.Length; j++)
                        Assert(rectangles[i].Bottom <= rectangles[j].Top || rectangles[j].Bottom <= rectangles[i].Top
                            || rectangles[i].Right <= rectangles[j].Left || rectangles[j].Right <= rectangles[i].Left, "多轴标题互相覆盖。");
            }
            Render(configuration, "titles-multiple-light");
            Assert(renderer.HorizontalTitles.Count == 3 && renderer.MissingSources == "", "三列数据或横排标题未绘制。");
            Assert(renderer.HorizontalTitles.All(entry => entry.DisplayText == entry.Label.Text), "常规宽度下短标题被错误省略。");
            foreach (var series in configuration.Series)
            {
                var scatter = plot.GetPlottables<Scatter>().Single(item => item.LegendText == series.Name);
                Assert(ReferenceEquals(scatter.Axes.YAxis, renderer.Axes[series.YAxisId]), "按键匹配错误或绑定错误的轴。");
            }
            Render(configuration, "titles-multiple-dark", true);
            var leftAxes = configuration with { Axes = configuration.Axes.Select(axis => axis.Direction == PlotAxisDirection.Y ? axis with { Position = PlotAxisPosition.Left } : axis).ToArray() };
            Render(leftAxes, "titles-three-left", true);
            var orderedTitles = renderer.HorizontalTitles.OrderBy(entry => entry.Label.LastRenderPixelRect.Left).Select(entry => entry.AxisId).ToArray();
            Assert(orderedTitles.SequenceEqual(new[] { "temperature", "voltage", "power" }), "横排标题顺序与对应轴线不一致。");
            Render(leftAxes with { Axes = leftAxes.Axes.Select(axis => axis.Direction == PlotAxisDirection.Y ? axis with { Position = PlotAxisPosition.Right } : axis).ToArray() }, "titles-three-right");
            Render(leftAxes with { Axes = leftAxes.Axes.Select(axis => axis.Direction == PlotAxisDirection.Y ? axis with { Title = "多通道采集的较长坐标轴标题及单位 (mW)" } : axis).ToArray() }, "titles-long-narrow", false, 480);
            Render(configuration with { Axes = configuration.Axes.Select(axis => axis with { TitleDisplay = PlotAxisTitleDisplay.AlongAxis }).ToArray() }, "titles-vertical");
            Assert(renderer.HorizontalTitles.Count == 0 && plot.Axes.Left.Label.Rotation == 270 && plot.Axes.Right.Label.Rotation == 90, "切回竖排残留横排布局。");
            Assert(!plot.RenderManager.RenderActions.OfType<HorizontalAxisTitles>().Any(), "切回竖排残留额外布局回调。");
            var sharedAxis = configuration with { Axes = configuration.Axes.Take(2).ToArray(), Series = configuration.Series.Select(series => series with { YAxisId = "power" }).ToArray() };
            Render(sharedAxis, "titles-single-left");
            Assert(plot.GetPlottables<Scatter>().All(line => ReferenceEquals(line.Axes.YAxis, renderer.Axes["power"])), "三个 Series 不能共用 Y 轴。");
            Render(sharedAxis with { Axes = [sharedAxis.Axes[0], sharedAxis.Axes[1] with { Position = PlotAxisPosition.Right }] }, "titles-single-right");
            Render(configuration with { Axes = configuration.Axes.Select(axis => axis.Id == "voltage" ? axis with { TitleDisplay = PlotAxisTitleDisplay.AlongAxis } : axis).ToArray() }, "titles-mixed");
            Assert(renderer.HorizontalTitles.Count == 2, "横竖标题没有按轴独立配置。");

            var control = new OperationPlot { Configuration = configuration, Series = [data[0] with { X = [0] }] };
            root.Children.Add(control);
            using var host = new HwndSource(new HwndSourceParameters("PlotErrors") { Width = 820, Height = 440, PositionX = -32000, PositionY = -32000, WindowStyle = unchecked((int)0x80000000) });
            host.RootVisual = root; PlotLayout(root, 820, 440);
            Assert(control.ErrorText.Contains("长度不匹配"), "全部数据无效时未显示长度错误。");
            control.Series = [data[0], data[0]]; PlotLayout(root, 820, 440);
            Assert(control.ErrorText.Contains("数据键重复") && control.ErrorText.Contains("power"), "重复键及缺失键未显示明确错误。");
            control.Series = data; PlotLayout(root, 820, 440);
            Assert(control.ErrorText == "" && control.HorizontalTitles.Count == 3, "更正数据后错误未消失或 WPF 未使用新布局。");
        });
    }
}
