using System.ComponentModel;
using System.IO;
using System.Windows.Controls;
using BarChip.Common.Models;
using FileOperation.Csv;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private sealed class DerivedChipFields
    {
        [DisplayName("测试判断")] public string Verdict { get; set; } = "";
        [DisplayName("功率合计")] public double? TotalPower { get; set; }
    }
    private static void TestCsvRowSources()
    {
        WithTemplateFiles(path =>
        {
            var context = new AppContext(path) { Condition = TemplateConditions() }; var calls = 0; var computed = new DerivedChipFields();
            context.CsvSources.RegisterRow("Analysis", "Chip 判断", row =>
            {
                calls++;
                // 测试规则仅验证逐行推断；不作为软件的生产合格判定。
                var powers = row.TestResults.Select(r => r?.GetType().GetProperty("Result")?.GetValue(r)).OfType<ResultItem>()
                    .Where(r => r.Pout.HasValue).Select(r => r.Pout!.Value).ToArray();
                computed.TotalPower = powers.Length == 0 ? null : powers.Sum();
                computed.Verdict = powers.Length == 0 ? "未测" : computed.TotalPower >= 10 ? "OK" : "NG";
                return computed;
            });
            var page = TemplatePage(context); page.AddDataColumnCommand.Execute(null);
            page.PublicSource = page.SourceChoices.Single(s => s.Key == "Analysis");
            page.PublicProperty = page.PropertyChoices.Single(p => p.Path == "Verdict"); page.PublicColumnPosition = 4;
            Assert(!page.CanPlaceAtTop && !page.PublicAtTop && page.PublicInRows && page.PublicProperty.Label == "测试判断", "派生来源未按 Chip 属性展示或可误放文件开头。");
            page.ApplyPublicFieldCommand.Execute(null);
            var field = page.Definition.PublicFields.Single();
            Assert(field.PerChip && page.FileChoices.All(c => c.Key != field.Id)
                && page.Snapshot().Columns[3].Value.Source == CsvValueSource.Common && page.Snapshot().Columns[3].Value.Path == "Analysis.Verdict", "推断列误绑定到文件数据。");
            var stationId = context.Condition.StationConditions[0].Id;
            var raw = new[]
            {
                new CsvAggregateRecord(new Dictionary<string, object?> { ["ChipNumber"] = 1, ["SlotNumber"] = 1 }, [new { StationId = stationId, Result = new ResultItem { Pout = 5 } }]),
                new CsvAggregateRecord(new { ChipNumber = 2, SlotNumber = 1 }, [new { StationId = stationId, Result = new ResultItem { Pout = 15 } }]),
                new CsvAggregateRecord(new { ChipNumber = 3, SlotNumber = 1 }, [])
            };
            calls = 0; var frozen = context.CsvSources.CaptureRows(raw);
            Assert(calls == 3 && !((Dictionary<string, object?>)raw[0].CommonData!).ContainsKey("Analysis"), "推断没有逐 Chip 执行一次或修改了调用方对象。");
            computed.Verdict = "已被后续计算修改";
            var document = context.CsvSources.CaptureDocument(new() { BarId = "BAR001" }); var exporter = new CsvExport();
            var preview = exporter.PreviewDocument(page.Snapshot(), document, frozen);
            Assert(preview.Rows.Skip(preview.HeaderRowIndex + 1).Select(r => r[3]).SequenceEqual(new[] { "NG", "OK", "未测" }) && calls == 3,
                "推断没有按当前 Chip 取值，或复用了可变对象的最后结果。");
            Complete(() => exporter.ExportDocumentAsync(path + "-template-output.csv", page.Snapshot(), document, frozen), new Grid());
            Assert(File.ReadAllText(path + "-template-output.csv") == preview.CsvText && calls == 3, "导出重复推断或与冻结预览不一致。");
            calls = 0; Assert(context.CsvSources.CaptureRows([]).Count == 0 && calls == 0, "空记录仍执行推断。");
            var invalid = page.Definition; invalid.FileFields.Add(field.Id);
            AssertThrows<InvalidDataException>(() => page.ImportJson(invalid.Json().ToString()));
            var saved = page.CurrentJson; Complete(page.SavePendingAsync, new Grid()); Assert(TemplatePage(context).CurrentJson == saved, "推断来源和列位置未持久化。");
            AssertThrows<ArgumentException>(() => context.CsvSources.Register("Analysis", "冲突的全局来源", () => computed));
            File.WriteAllText(path + "-template-output.csv", "保留原文件");
            context.CsvSources.RegisterRow<DerivedChipFields>("Analysis", "Chip 判断", _ => throw new InvalidOperationException("判断规则不可用"));
            Assert(page.Error.Contains("计算失败") && !page.ExportExampleCommand.CanExecute(null), "推断失败仍允许导出旧值。");
            AssertThrows<InvalidOperationException>(() => Complete(() => page.ExportSampleToAsync(path + "-template-output.csv"), new Grid()));
            Assert(File.ReadAllText(path + "-template-output.csv") == "保留原文件", "推断失败覆盖了已有文件。");
            context.CsvSources.Remove("Analysis"); Assert(page.Error.Contains("来源不存在"), "移除逐行来源后静默改用其他字段。");
        });
    }
}
