using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using BarChip.Common.Models;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FileOperation.Csv;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void WithTemplateFiles(Action<string> action) => WithParameterFile(path =>
    {
        try { action(path); }
        finally
        {
            foreach (var suffix in new[] { "-csv-template", "-template-output.csv", "-theme" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
            foreach (var name in new[] { "template-models", "template-legacy" })
            {
                var directory = Path.Combine(Path.GetDirectoryName(path)!, name);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    });
    private static ProcessCondition TemplateConditions()
    {
        var condition = new ProcessCondition();
        for (var i = 0; i < 2; i++)
        {
            var station = new StationCondition { Id = Guid.NewGuid(), Info = new() { Description = i == 0 ? "高温" : "常温", Prefix = i == 0 ? "H" : "N" } };
            station.SpectralCondition!.ConditionItems.Add(new CustomConditionItem { PointId = Guid.NewGuid(), Name = "100mA", Value = 100 });
            station.SpectralCondition.ConditionItems.Add(new CustomConditionItem { PointId = Guid.NewGuid(), Name = "200mA", Value = 200 });
            condition.StationConditions.Add(station);
        }
        return condition;
    }
    private static CsvTemplateDesignerViewModel TemplatePage(AppContext context)
    {
        var page = new CsvTemplateDesignerViewModel(context);
        Complete(() => page.LoadedCommand.ExecuteAsync(null), new Grid());
        Assert(page.CanEdit, "模板页加载失败：" + page.Error);
        return page;
    }
    private static void SelectTemplateMetrics(CsvTemplateDesignerViewModel page)
    {
        var definition = page.Definition;
        definition.Stations = definition.StationSnapshots.Select(s => s.StationId).ToList();
        definition.Metrics = ["Ith", "PeakPower"];
        page.UpdateDefinition(definition.Json());
    }
    private static void TestCsvTemplateDocument()
    {
        WithTemplateFiles(path =>
        {
            var stationA = Guid.NewGuid(); var stationB = Guid.NewGuid(); var pointA = Guid.NewGuid(); var pointB = Guid.NewGuid();
            var template = new CsvDocumentTemplate
            {
                PreambleRows = [
                    [new() { Text = "时间" }, new() { Source = CsvValueSource.Document, Path = "Time", Format = "yyyy-MM-dd HH:mm:ss" }],
                    [new() { Text = "人员" }, new() { Source = CsvValueSource.Document, Path = "Tester" }], []],
                Columns = [
                    new() { Header = "Chip", Value = new() { Source = CsvValueSource.Common, Path = "Chip" } },
                    new() { Header = "H,Ith", Value = new() { Source = CsvValueSource.Test, TestKey = stationA.ToString("D"), Path = "Result.Ith", Format = "F3" } },
                    new() { Header = "N_Ith", Value = new() { Source = CsvValueSource.Test, TestKey = stationB.ToString("D"), Path = "Result.Ith" } },
                    new() { Header = "点位", Value = new() { Source = CsvValueSource.Test, TestKey = stationA.ToString("D"), CollectionPath = "Result.OsaPoints", ItemKey = pointA.ToString("D"), Path = "PeakPower", Format = "F2" } }]
            };
            var document = new { Time = new DateTime(2026, 10, 26, 9, 0, 0), Tester = "张\"三,\r\n测试" };
            var result = new ResultItem { Ith = 12.35, OsaPoints = [new() { PointId = pointB, PeakPower = 99 }, new() { PointId = pointA, PeakPower = -20.25 }] };
            object[] tests = [new { StationId = stationB, Result = new ResultItem { Ith = 20 } }, new { StationId = stationA, Result = result }];
            CsvAggregateRecord[] rows = [new(new { Chip = 2 }, tests), new(new { Chip = 1 }, [tests[1]])];
            var exporter = new CsvExport(); var preview = exporter.PreviewDocument(template, document, rows);
            Assert(preview.HeaderRowIndex == 3 && preview.Rows.Count == 6 && preview.Rows[2].Count == 0, "说明行或表头位置错误。");
            Assert(preview.Rows[4].SequenceEqual(new[] { "2", "12.350", "20", "-20.25" }), "工位乱序或点位乱序取值错误。");
            Assert(preview.Rows[5][0] == "1" && preview.Rows[5][2] == "", "记录顺序或缺测留空错误。");
            Assert(preview.CsvText.Contains("\"张\"\"三,\r\n测试\"") && preview.CsvText.Contains("\"H,Ith\""), "CSV 转义错误。");
            var file = path + "-template-output.csv";
            exporter.ExportDocumentAsync(file, template, document, rows).GetAwaiter().GetResult();
            Assert(File.ReadAllText(file) == preview.CsvText && File.ReadAllBytes(file).Take(3).SequenceEqual(new byte[] { 239, 187, 191 }), "文件与预览不一致或 BOM 丢失。");
            var saved = File.ReadAllBytes(file);
            template.Columns[1].Value.Path = "Result.DoesNotExist";
            try { exporter.ExportDocumentAsync(file, template, document, rows).GetAwaiter().GetResult(); throw new Exception("无效路径未报错。"); }
            catch (CsvDocumentException ex) { Assert(ex.ColumnIndex == 1 && ex.Message.Contains("DoesNotExist"), "错误未定位到列和属性路径。"); }
            Assert(saved.SequenceEqual(File.ReadAllBytes(file)), "取值失败损坏原文件。");
            template.Columns[1].Value.Path = "Result.Ith";
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            AssertThrows<OperationCanceledException>(() => exporter.ExportDocumentAsync(file, template, document, rows, cancel.Token).GetAwaiter().GetResult());
            using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { exporter.ExportDocumentAsync(file, template, document, rows).GetAwaiter().GetResult(); throw new Exception("锁定文件不应被替换。"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            Assert(saved.SequenceEqual(File.ReadAllBytes(file)) && !Directory.GetFiles(Path.GetDirectoryName(file)!, Path.GetFileName(file) + ".*.tmp").Any(), "失败或取消留下损坏文件或临时文件。");
            AssertThrows<CsvDocumentException>(() => exporter.PreviewDocument(template, document, [new(null, [tests[1], tests[1]])]));
            result.OsaPoints[0].PointId = pointA;
            AssertThrows<CsvDocumentException>(() => exporter.PreviewDocument(template, document, rows));
            result.OsaPoints = [];
            Assert(exporter.PreviewDocument(template, document, rows).Rows[4][3] == "", "缺失点位未留空。");
            Assert(exporter.PreviewDocument(template, document, []).Rows.Count == 4, "空数据仍应保留说明行和表头。");
            template.PreambleRows.Clear(); template.Columns[2].Header = template.Columns[1].Header;
            var culture = CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE"); Assert(exporter.PreviewDocument(template, document, rows).Rows[1][1] == "12.350", "数值输出随系统区域变化。"); }
            finally { CultureInfo.CurrentCulture = culture; }
            Assert(exporter.PreviewDocument(CsvDocumentJson.Deserialize(CsvDocumentJson.Serialize(template)), document, rows).HeaderRowIndex == 0, "无说明行或模板往返失败。");
        });
    }
}
