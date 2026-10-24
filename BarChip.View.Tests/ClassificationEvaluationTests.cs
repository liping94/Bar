using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using BarChip.Common.Models;
using BarChip.Flow;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static ClassificationRule ConfigureGradeRule(StationCondition station, GradeMetricTarget target, double start)
    {
        station.Classification.EnabledMetricKeys.Add(GradeMetadata.Key(target));
        var rule = new ClassificationRule { Target = target };
        for (var i = 0; i < 10; i++) { rule.Ranges[i].Min = start + i; rule.Ranges[i].Max = start + i + 1; }
        station.Classification.Rules.Add(rule); return rule;
    }

    private static void TestClassificationEvaluation()
    {
        var station = CreateContext().Condition!.StationConditions[0];
        var rule = ConfigureGradeRule(station, new(nameof(ResultItem.Ith)), 0);
        station.Classification.Grades[0].Name = "优选";
        var plan = ClassificationService.CreatePlan(station);
        for (var i = 0; i < 10; i++)
        {
            var atMin = plan.Evaluate(new() { Ith = i }).Single();
            var inside = plan.Evaluate(new() { Ith = i + .5 }).Single();
            Assert(atMin.Status == GradeMatchStatus.Matched && atMin.Grade!.Number == i + 1 && inside.Grade!.Number == i + 1,
                "左边界或区间内部没有匹配正确档位。");
        }
        foreach (var value in new[] { -.1, 10d, 20d })
        {
            var ng = plan.Evaluate(new() { Ith = value }).Single();
            Assert(ng.Status == GradeMatchStatus.NG && ng.Grade is null && ng.Matches.Count == 0 && ng.Value == value, "区间外和最后一档 Max 应返回 NG。");
        }
        var matched = plan.Evaluate(new() { Ith = .5 }).Single();
        Assert(matched.Grade!.Name == "优选" && matched.Grade.Color == station.Classification.Grades[0].Color, "缺少档位名称和颜色。");
        station.Classification.Grades[0].Name = "后续配置"; station.Classification.Grades[0].Color = "#123456";
        rule.Ranges[0].Max = 2;
        var conflict = ClassificationService.Evaluate(station, new() { Ith = 1.5 }).Single();
        Assert(conflict.Status == GradeMatchStatus.Conflict && conflict.Grade is null
            && conflict.Matches.Select(g => g.Number).SequenceEqual(new[] { 1, 2 }) && conflict.Matches[0].Color == "#123456",
            "多档命中应返回全部档位明细，不得取首档。");
        Assert(matched.Grade.Name == "优选" && matched.MatchedIntervals[0].Max == 1
            && plan.Evaluate(new() { Ith = .5 }).Single().Grade!.Name == "优选", "编辑配置改变了历史结果、区间或运行快照。");
        foreach (var invalid in new double?[] { null, double.NaN, double.PositiveInfinity })
            Assert(plan.Evaluate(new() { Ith = invalid }).Single().Status == GradeMatchStatus.InvalidResult, "缺测或非法值不应冒充零、NG 或有效档位。");
        rule.Ranges[0].Min = rule.Ranges[0].Max;
        AssertThrows<InvalidOperationException>(() => ClassificationService.CreatePlan(station));
        rule.IsEnabled = false;
        Assert(ClassificationService.Evaluate(station, new()).Count == 0, "停用规则不应参与分档。");
    }

    private static void TestClassificationCollectionEvaluation()
    {
        var context = CreateContext(); var page = ClassificationPage(context, 2); var station = page.Station!;
        var points = station.SpectralCondition!.ConditionItems;
        var first = new GradeMetricTarget(nameof(OsaPoint.CenterWavelength), nameof(ResultItem.OsaPoints), points[0].PointId);
        var second = first with { PointId = points[1].PointId };
        ConfigureGradeRule(station, first, 970); ConfigureGradeRule(station, second, 970);
        var plan = ClassificationService.CreatePlan(station);
        var result = new ResultItem { OsaPoints = new[]
        {
            new OsaPoint { PointId = second.PointId!.Value, CenterWavelength = 973.5 },
            new OsaPoint { PointId = first.PointId!.Value, CenterWavelength = 970.5 }
        }};
        var matches = plan.Evaluate(result);
        Assert(matches[0].Grade!.Number == 1 && matches[1].Grade!.Number == 4, "每个点应独立按 ID 匹配，不能按结果数组位置或 AND 合并。");
        points.Move(0, 1); Assert(plan.Evaluate(result)[0].Grade!.Number == 1, "配置重排改变运行计划。");
        result.OsaPoints[1].CenterWavelength = 1000;
        matches = plan.Evaluate(result);
        Assert(matches[0].Status == GradeMatchStatus.NG && matches[1].Grade!.Number == 4, "某个属性 NG 不应覆盖其他属性的档位。");
        result.OsaPoints = new[] { result.OsaPoints[0] };
        Assert(plan.Evaluate(result)[0].Status == GradeMatchStatus.InvalidResult, "缺失点位未返回无效数据。");
        result.OsaPoints = new[] { result.OsaPoints[0], result.OsaPoints[0].Snapshot() };
        Assert(plan.Evaluate(result)[1].Status == GradeMatchStatus.InvalidResult, "重复点位不应任取一个分档。");
    }

    private static void TestClassificationResultCapture()
    {
        var point = new OperationSpectralPoint(0, 0, "第一点", 100, false, false) { PointId = Guid.NewGuid() };
        var run = new OperationRunData(Guid.NewGuid(), Guid.NewGuid(), "Bar", 1, 2, new[] { point });
        AssertThrows<InvalidOperationException>(() => run.RecordSpectralResult(970, -20));
        run.BeginChip(1); run.SpectralPoint = point; run.Result.Ith = 20;
        run.RecordSpectralResult(970, -20); run.RecordSpectralResult(971, -21);
        var measurement = run.Capture();
        Assert(measurement.Result.OsaPoints.Length == 1 && measurement.Result.OsaPoints[0].PointId == point.PointId && measurement.Result.OsaPoints[0].CenterWavelength == 971,
            "上报结果应使用当前配置点身份，同点更新不得产生重复点。");
        run.Result.OsaPoints[0].CenterWavelength = 999; run.Result.Ith = 30;
        Assert(measurement.Result.Ith == 20 && measurement.Result.OsaPoints[0].CenterWavelength == 971, "测量记录与可变结果共享引用。");
        run.SpectralPoint = point with { PointId = Guid.NewGuid() };
        AssertThrows<InvalidOperationException>(() => run.RecordSpectralResult(970, -20));
        run.SpectralPoint = point; AssertThrows<ArgumentException>(() => run.RecordSpectralResult(double.NaN, -20));
        run.BeginChip(2); Assert(run.Result.OsaPoints.Length == 0 && run.Result.Ith is null, "下一颗 Chip 继承了上颗测量值。");
        run.SpectralPoint = point; run.RecordSpectralResult(null, -25);
        Assert(run.Capture().Result.OsaPoints[0].CenterWavelength is null, "缺测被填充成默认数值。");
    }

    private static void TestClassificationOperation()
    {
        WithParameterFile(path =>
        {
            var services = OperationServices(); var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { ChipsPerBar = 3, SlotsPerColumn = 1, MagazineColumns = 1 };
            var station = OperationStation(services, 0, 2);
            var points = station.SpectralCondition!.ConditionItems;
            ConfigureGradeRule(station, new(nameof(OsaPoint.CenterWavelength), nameof(ResultItem.OsaPoints), points[0].PointId), 970);
            var conflict = ConfigureGradeRule(station, new(nameof(OsaPoint.CenterWavelength), nameof(ResultItem.OsaPoints), points[1].PointId), 972);
            conflict.Ranges[0].Max = 975;
            station.Classification.Grades[0].Name = "优选";
            station.FlowConfiguration!.Nodes.Single(n => n.GetActionId() == "builtin.osa").Script = """
                var data = Context.GetData<BarChip.Flow.OperationRunData>();
                data.RecordSpectrum(new double[] { 970, 971, 972 }, new double[] { -30, -20, -25 });
                double? center = data.SpectralPoint.Position == 1 ? 973.5
                    : data.ChipNumber == 1 ? 970.5 : data.ChipNumber == 2 ? 980 : null;
                data.RecordSpectralResult(center, -20);
                data.Result.Ith = data.ChipNumber;
                data.SetVerdict(true);
                """;
            context.Condition.StationConditions.Add(station);
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            var view = new OperationView { DataContext = page }; using var host = ThemeHost(view);
            var trace = PresentationTraceSources.DataBindingSource; var old = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            var theme = new ThemeService(path + "-theme");
            try
            {
                TrialTask(view, async () => { await page.LoadedCommand.ExecuteAsync(null); page.SelectAllCommand.Execute(null); await page.StartCommand.ExecuteAsync(null); });
                Assert(page.Message == "" && page.RecordCount == 3, page.Message);
                var rows = page.Results.OrderBy(r => r.ChipNumber).ToArray();
                Assert(rows[0].Measurement.Grades[0].Grade!.Number == 1 && rows[1].Measurement.Grades[0].Status == GradeMatchStatus.NG
                    && rows[2].Measurement.Grades[0].Status == GradeMatchStatus.InvalidResult, "实际脚本 → ResultItem → 判档 → 测试记录链路错误。");
                Assert(rows.All(r => r.Measurement.Grades[1].Status == GradeMatchStatus.Conflict && r.Measurement.Grades[1].Matches.Count == 2), "运行结果丢失冲突明细。");
                Assert(rows.All(r => r.Verdict == "OK"), "每属性分档不应擅自改变已有合格判定。");
                Assert(rows[0].Measurement.Result.Ith == 1 && rows[2].Measurement.Result.Ith == 3, "跨 Chip 结果未隔离。");
                station.Classification.Grades[0].Name = "新名称"; station.Classification.Grades[0].Color = "#123456";
                Assert(rows[0].Measurement.Grades[0].Grade!.Name == "优选" && rows[0].Measurement.Grades[0].Grade!.Color != "#123456", "历史结果跟随当前配置变化。");
                var csv = page.CreateCsv();
                Assert(csv.Split(Environment.NewLine).Length == 4 && csv.Contains("分档结果(JSON)") && csv.Contains("Conflict")
                    && csv.Contains("优选") && csv.Contains(points[0].PointId.ToString()), "CSV 未保留状态、档位颜色/名称或稳定点位身份。");
                Complete(theme.InitializeAsync, view); page.DockTab = 0;
                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), view); PlotLayout(view, 1920, 1080);
                    var summary = Descendants<TextBlock>(view).First(t => ReferenceEquals(t.DataContext, rows[0]) && t.Text == rows[0].GradeSummary);
                    var tooltip = (ToolTip)summary.ToolTip; tooltip.PlacementTarget = summary; tooltip.IsOpen = true; PlotLayout(view, 1920, 1080); tooltip.UpdateLayout();
                    Assert(Descendants<TextBlock>(tooltip).Any(t => t.Text == "优选") && Descendants<TextBlock>(tooltip).Any(t => t.Text == "档位冲突"), "分档浮层未展示匹配名称和冲突信息。");
                    AssertColor(Descendants<TextBlock>(tooltip).First(t => t.Text == "档位冲突" && t.IsVisible).Foreground,
                        mode == ThemeMode.Light ? "#805600" : "#FBBF24", "分档冲突主题色");
                    Assert(Descendants<Border>(tooltip).Where(b => b.IsVisible).All(b => b.BorderThickness == new Thickness(0)), "分档明细仍有装饰边框。");
                    Assert(Descendants<Border>(tooltip).Any(b => b.Background is System.Windows.Media.SolidColorBrush brush
                        && brush.Color.ToString() == "#FF8B93DC"), "分档颜色未使用判档快照。");
                    ClassificationPreview(view, $"operation-grades-{mode.ToString().ToLowerInvariant()}");
                    ClassificationPreview(tooltip, $"grade-details-{mode.ToString().ToLowerInvariant()}");
                    tooltip.IsOpen = false;
                }
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(10)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = old; File.Delete(path + "-theme"); }
        });
    }
}
