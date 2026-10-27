using System.IO;
using System.Windows.Controls;
using BarChip.View.Models;
using FileOperation.Csv;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestCsvFlexibleColumns()
    {
        WithTemplateFiles(path =>
        {
            var conditions = TemplateConditions(); var context = new AppContext(path) { Condition = conditions }; var page = TemplatePage(context);
            var originalKeys = page.OutputColumns.Select(c => c.Key).ToArray();
            var originalValues = page.DataRows.Select(row => originalKeys.Zip(row.Cells).ToDictionary(p => p.First, p => p.Second)).ToArray();
            var preamble = page.HeaderLine;
            page.AddDataColumnCommand.Execute(null);
            Assert(page.IsLiteralSource && page.PublicInRows && !page.PublicAtTop, "新增数据列未默认固定内容和逐行输出。");
            page.PublicName = "设备代号"; page.PublicText = "DEV,\"一\"\r\nA"; page.PublicColumnPosition = 4; page.ApplyPublicFieldCommand.Execute(null);
            var literalId = page.Definition.PublicFields.Single().Id; var literalKey = "common|" + literalId;
            Assert(page.Error == "" && !page.IsPublicOpen && page.HeaderLine == preamble, "固定内容列未保存或误加到文件说明行。");
            Assert(page.OutputColumns.Select(c => c.Key).SequenceEqual(originalKeys.Take(3).Append(literalKey).Concat(originalKeys.Skip(3)))
                && page.DataRows.All(r => r.Cells[3] == "DEV,\"一\"\r\nA"), "固定内容没有插到两列工位结果之间并逐行重复。");
            Assert(page.OutputGroups.Select(g => g.Width).SequenceEqual(new[] { 272d, 136d, 136d, 136d, 272d }), "插入公共列后分组跨度没有按连续列拆分。");
            page.AddDataColumnCommand.Execute(null); page.PublicSource = page.SourceChoices.Single(s => s.Key == "chip");
            page.PublicProperty = page.PropertyChoices.Single(p => p.Path == "ChipNumber"); page.PublicName = "复写编号";
            page.PublicColumnPosition = page.OutputColumns.Count + 1; page.ApplyPublicFieldCommand.Execute(null);
            Assert(page.DataRows.Select(r => r.Cells.Last()).SequenceEqual(new[] { "1", "2", "3" }), "末尾的 Chip 属性列没有按当前 Chip 取值。");
            page.AddDataColumnCommand.Execute(null); page.PublicName = "留空"; page.PublicText = ""; page.PublicColumnPosition = 1; page.ApplyPublicFieldCommand.Execute(null);
            Assert(page.OutputColumns[0].Header == "留空" && page.DataRows.All(r => r.Cells[0] == ""), "空白列被过滤或不能放在首列。");
            var beforeMove = page.CurrentJson; page.EditColumnCommand.Execute(page.OutputColumns.Single(c => c.Key == literalKey));
            page.ColumnPosition = page.OutputColumns.Count;
            Assert(page.OutputColumns.Last().Key == literalKey && page.ColumnPosition == page.OutputColumns.Count, "列不能跨工位移动到末尾。");
            var afterMove = page.CurrentJson; page.Undo(); Assert(page.CurrentJson == beforeMove, "任意位置移动无法撤销。"); page.Redo(); Assert(page.CurrentJson == afterMove, "任意位置移动无法重做。");
            page.MoveColumnLeftCommand.Execute(null); page.MoveColumnRightCommand.Execute(null);
            Assert(page.OutputColumns.Last().Key == literalKey, "逐列左移右移越过分组后出错。");
            page.SelectedOutputColumn!.Header = "客户设备列"; page.EndEdit();
            page.EditColumnSourceCommand.Execute(null); page.PublicText = "已修改"; page.ApplyPublicFieldCommand.Execute(null);
            Assert(page.OutputColumns.Last().Key == literalKey && page.OutputColumns.Last().Header == "客户设备列"
                && page.DataRows.All(r => r.Cells.Last() == "已修改"), "修改固定内容丢失列位置或覆盖手工表头。");
            var beforeSelection = page.OutputColumns.Select(c => c.Key).ToArray();
            page.CommonChoices.Single(c => c.Key == literalId).Selected = false; page.CommonChoices.Single(c => c.Key == literalId).Selected = true;
            Assert(page.OutputColumns.Select(c => c.Key).SequenceEqual(beforeSelection), "取消勾选再恢复丢失指定位置。");
            page.ResultMetrics.Single(m => m.Key == "Ith").Selected = true;
            Assert(page.OutputColumns.Where(c => beforeSelection.Contains(c.Key)).Select(c => c.Key).SequenceEqual(beforeSelection), "新增测试指标打乱已设置的列顺序。");
            var firstStation = page.Definition.Stations[0]; page.MoveStationRightCommand.Execute(firstStation);
            Assert(page.OutputColumns.Where(c => c.Group != "common").Last().Group == firstStation && page.OutputColumns.Last().Key == literalKey,
                "工位整体移动失效或挪走了末尾独立列。");
            for (var row = 0; row < 3; row++)
            foreach (var (key, value) in originalValues[row])
                Assert(page.DataRows[row].Cells[page.OutputColumns.ToList().FindIndex(c => c.Key == key)] == value, "移动列后表头与原始值不对应。");
            Complete(page.SavePendingAsync, new Grid());
            var saved = page.CurrentJson; var restored = TemplatePage(context);
            Assert(restored.CurrentJson == saved && restored.CsvText == page.CsvText, "保存重载丢失独立列或跨工位顺序。");
            restored.ImportJson(page.Snapshot().Designer!.ToString()); Assert(restored.CurrentJson == saved, "导入模板丢失列顺序。");
            Complete(() => restored.ExportSampleToAsync(path + "-template-output.csv"), new Grid());
            Assert(File.ReadAllText(path + "-template-output.csv") == restored.CsvText, "任意位置列预览与导出不一致。");
            var invalid = restored.Definition; invalid.ColumnOrder.Add("common|不存在");
            AssertThrows<InvalidDataException>(() => restored.ImportJson(invalid.Json().ToString())); Assert(restored.CurrentJson == saved, "非法列顺序破坏当前模板。");
            restored.DeletePublicFieldCommand.Execute(literalId);
            Assert(restored.Error == "" && !restored.Definition.ColumnOrder.Contains(literalKey) && restored.OutputColumns.All(c => c.Key != literalKey), "删除字段留下失效排序引用。");
            restored.Undo(); Assert(restored.CurrentJson == saved, "撤销删除没有恢复内容及位置。");
            var pointId = conditions.StationConditions[0].SpectralCondition!.ConditionItems[0].PointId.ToString("D");
            conditions.StationConditions[0].SpectralCondition!.ConditionItems.RemoveAt(0); restored.RefreshSources(); restored.SynchronizeConditionsCommand.Execute(null);
            Assert(restored.Error == "" && restored.Definition.ColumnOrder.All(k => !k.Contains("|" + pointId + "|"))
                && restored.OutputColumns.Last().Key == literalKey, "点位删除后同步未清理排序引用或丢失独立列位置。");
        });
        WithTemplateFiles(path =>
        {
            var page = TemplatePage(new AppContext(path)); page.AddDataColumnCommand.Execute(null);
            page.PublicName = "独立列"; page.PublicText = "固定内容"; page.PublicColumnPosition = 2; page.ApplyPublicFieldCommand.Execute(null);
            Assert(page.HasNoStations && page.Error == "" && page.DataRows.All(r => r.Cells[1] == "固定内容"), "空工位不能插入逐行固定内容。");
        });
    }
}
