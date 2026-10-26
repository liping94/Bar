using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using BarChip.Common.Models;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.View.Conditions;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestRuleParticipationCheckboxes()
    {
        var context = CreateContext();
        var station = context.Condition!.StationConditions[0];
        var qualification = ConfigureQualification(station, new(nameof(ResultItem.Ith)), 10, 20);
        ConfigureQualification(station, new(nameof(ResultItem.Vop)), 0, 10);
        var grade = ConfigureGradeRule(station, new(nameof(ResultItem.Ith)), 20);
        ConfigureGradeRule(station, new(nameof(ResultItem.Vop)), 0);
        var result = new ResultItem { Ith = 0, Vop = 5 };

        var qualificationPage = new QualificationViewModel(context);
        NavigatePage(qualificationPage, station.Id);
        var qualificationView = new QualificationView { DataContext = qualificationPage };
        using (var host = ThemeHost(qualificationView))
        {
            PlotLayout(qualificationView, 1366, 900);
            var row = qualificationPage.Rules[0];
            var checkbox = Descendants<CheckBox>(qualificationView).Single(c => ReferenceEquals(c.DataContext, row));
            var combo = Descendants<ComboBox>(qualificationView).Single(c => ReferenceEquals(c.DataContext, row));
            Assert(result.EvaluateQualification(station).Status == QualificationStatus.Failed, "勾选的越界行应参与合格判断。");
            ((IToggleProvider)new CheckBoxAutomationPeer(checkbox)).Toggle();
            PlotLayout(qualificationView, 1366, 900);
            var evaluated = result.EvaluateQualification(station);
            Assert(!qualification.IsEnabled && !combo.IsEnabled && !row.CanEditRange
                && evaluated.IsQualified && evaluated.Items.Single().RuleNumber == 2,
                "取消勾选必须同时禁止编辑，并将该行排除出合格判断及明细。");
            Assert(qualification.Min == 10 && qualification.Max == 20 && qualificationPage.Liv.AvailableMetrics.Count == 2
                && row.SelectionHint == "不参与判断 · 配置保留", "停用行改变了配置、左侧属性状态或未明确提示不参与判断。");
            ((IToggleProvider)new CheckBoxAutomationPeer(checkbox)).Toggle();
            PlotLayout(qualificationView, 1366, 900);
            Assert(combo.IsEnabled && row.CanEditRange && result.EvaluateQualification(station).Status == QualificationStatus.Failed,
                "重新勾选未按保留的范围恢复判断。");
        }

        var classificationPage = new ClassificationViewModel(context);
        NavigatePage(classificationPage, station.Id);
        var classificationView = new ClassificationView { DataContext = classificationPage };
        using (var host = ThemeHost(classificationView))
        {
            PlotLayout(classificationView, 1920, 900);
            var row = classificationPage.Rules[0];
            var checkbox = Descendants<CheckBox>(classificationView).Single(c => ReferenceEquals(c.DataContext, row));
            var combo = Descendants<ComboBox>(classificationView).Single(c => ReferenceEquals(c.DataContext, row));
            Assert(result.EvaluateGrades(station)[0].Status == GradeMatchStatus.NG, "勾选的行应参与分档。");
            ((IToggleProvider)new CheckBoxAutomationPeer(checkbox)).Toggle();
            PlotLayout(classificationView, 1920, 900);
            var evaluated = result.EvaluateGrades(station);
            Assert(!grade.IsEnabled && !combo.IsEnabled && !row.CanEditRange
                && evaluated.Single().RuleNumber == 2 && evaluated[0].Status == GradeMatchStatus.Matched,
                "取消勾选必须同时禁止编辑，并将该行排除出分档计算及明细。");
            Assert(grade.Ranges[0].Min == 20 && grade.Ranges[9].Max == 30 && classificationPage.AvailableMetrics.Count == 2
                && row.SelectionHint == "不参与分档 · 配置保留", "停用行改变了档位范围、左侧属性状态或未明确提示不参与分档。");
            ((IToggleProvider)new CheckBoxAutomationPeer(checkbox)).Toggle();
            PlotLayout(classificationView, 1920, 900);
            Assert(combo.IsEnabled && row.CanEditRange && result.EvaluateGrades(station)[0].Status == GradeMatchStatus.NG,
                "重新勾选未按保留的范围恢复分档。");
        }
    }

    private static void TestRuleParticipationPersistenceAndAction()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            context.InitParam.GetAwaiter().GetResult();
            var station = context.Condition!.StationConditions[0];
            var missingPoint = new GradeMetricTarget(nameof(OsaPoint.CenterWavelength), nameof(ResultItem.OsaPoints), Guid.NewGuid());
            ConfigureQualification(station, new(nameof(ResultItem.Ith)), 10, 20).IsEnabled = false;
            ConfigureQualification(station, missingPoint, 970, 980, QualificationGroup.Osa).IsEnabled = false;
            ConfigureQualification(station, new(nameof(ResultItem.Vop)), 0, 10);
            station.Qualification.Rules.Add(new() { IsEnabled = false });
            ConfigureGradeRule(station, new(nameof(ResultItem.Ith)), 20).IsEnabled = false;
            ConfigureGradeRule(station, missingPoint, 970).IsEnabled = false;
            ConfigureGradeRule(station, new(nameof(ResultItem.Vop)), 0);
            station.Classification.Rules.Add(new() { IsEnabled = false });
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "未勾选的缺失点位或未填写范围阻断保存。");

            var restored = new AppContext(path);
            restored.InitParam.GetAwaiter().GetResult();
            station = restored.Condition!.StationConditions[0];
            Assert(station.Qualification.Rules.Select(r => r.IsEnabled).SequenceEqual(new[] { false, false, true, false })
                && station.Classification.Rules.Select(r => r.IsEnabled).SequenceEqual(new[] { false, false, true, false }),
                "保存恢复后行参与标志发生变化。");
            var process = new ProcessDefinition("行参与判断").Add(new StationDefinition("工位").WithSettings(station).Add(new GradeChargeAction()));
            var data = new OperationRunData(station.Id, Guid.NewGuid(), "Bar", 1, 3, []);
            data.BeginChip(1); data.Result.Vop = 5;
            var outcome = new ProcessRunner<OperationRunData>(process).RunAsync(data).GetAwaiter().GetResult();
            Assert(outcome.State == FlowExecutionState.Completed && data.Passed == true
                && data.Qualification!.Items.Single().RuleNumber == 3 && data.Grades.Single().RuleNumber == 3,
                "实际 Action 未忽略停用的缺测、缺失点位或空白行。");

            station.Qualification.Rules[0].IsEnabled = true;
            station.Classification.Rules[0].IsEnabled = true;
            data.BeginChip(2); data.Result.Ith = 0; data.Result.Vop = 5;
            outcome = new ProcessRunner<OperationRunData>(process).RunAsync(data).GetAwaiter().GetResult();
            Assert(outcome.State == FlowExecutionState.Completed && data.Passed == false
                && data.Qualification!.Items.Count == 2 && data.Grades.Count == 2 && data.Grades[0].Status == GradeMatchStatus.NG,
                "重新勾选后 Action 未恢复该行的判断和分档。");

            foreach (var row in station.Qualification.Rules) row.IsEnabled = false;
            foreach (var row in station.Classification.Rules) row.IsEnabled = false;
            data.BeginChip(3);
            outcome = new ProcessRunner<OperationRunData>(process).RunAsync(data).GetAwaiter().GetResult();
            Assert(outcome.State == FlowExecutionState.Completed && data.Passed is null
                && data.Qualification!.Status == QualificationStatus.NotConfigured && data.Qualification.Items.Count == 0 && data.Grades.Count == 0,
                "全部取消勾选时仍生成合格结论或分档明细。");
            Assert(station.Qualification.Rules.Count == 4 && station.Qualification.Rules[0].Min == 10
                && station.Classification.Rules.Count == 4 && station.Classification.Rules[0].Ranges[0].Min == 20,
                "判定过程删除或修改了未勾选行的配置。");
        });
    }
}
