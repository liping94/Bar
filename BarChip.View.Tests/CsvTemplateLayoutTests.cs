using System.ComponentModel;
using System.Reflection;
using System.Windows.Controls;
using BarChip.Common.Models;
using BarChip.View.Models;
using BarChip.View.Services;
using FileOperation.Csv;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;
internal static partial class Program
{
    private sealed class ExportGlobals
    {
        public string Device { get; set; } = "DEV,\"一\"\r\nA";
        public bool Enabled { get; set; }
        public double Zero { get; set; }
        public string? Empty { get; set; }
        public ExportEnvironment? Environment { get; set; }
        [Browsable(false)] public string PrivateForExport => "不公开";
    }
    private sealed class ExportEnvironment { public double Temperature { get; set; } = 23.5; }
    private static void TestCsvPublicSources()
    {
        WithTemplateFiles(path =>
        {
            var context = new AppContext(path); var globals = new ExportGlobals(); context.CsvSources.Register("Global", "全局对象", () => globals);
            var page = TemplatePage(context); var fields = new CsvTemplateCatalog(context.Condition, context.CsvSources).PublicFields;
            Assert(fields.Any(f => f.Path == "Global.Environment.Temperature") && fields.All(f => !f.Path.EndsWith("PrivateForExport")), "空对象属性未发现或暴露禁用字段。");
            var state = page.Definition; var field = new CsvPublicDefinition { SourceId = "Global", Path = "Device", Label = "设备编号" };
            state.PublicFields.Add(field); state.FileFields.Add(field.Id); state.Common.Add(field.Id); page.UpdateDefinition(state.Json());
            Assert(page.Snapshot().PreambleRows.Any(r => r.Any(c => c.Path == "Global.Device")) && page.Snapshot().Columns.Last().Value.Path == "Global.Device", "分组公共字段未生成绑定。");
            Assert(!page.CurrentJson.Contains("DEV,"), "模板保存了来源当前值。");
            var captured = context.CsvSources.CaptureDocument(new CsvFileInfo { BarId = "实际Bar" }); globals.Device = "更新设备"; globals.Environment = new();
            var exporter = new CsvExport(); var preview = exporter.PreviewDocument(page.Snapshot(), captured, [new(new CsvChipInfo { BarId = "实际Bar", ChipNumber = 3 }, [])]);
            Assert(preview.Rows.Last().Last().Contains("DEV,") && !preview.CsvText.Contains("更新设备"), "公共值没有冻结。");
            page.RefreshSources(); Assert(page.CsvText.Contains("更新设备"), "未读取同一对象的新值。");
            state = page.Definition;
            foreach (var property in new[] { "Enabled", "Zero", "Empty", "Environment.Temperature" })
            {
                var added = new CsvPublicDefinition { SourceId = "Global", Path = property, Label = property }; state.PublicFields.Add(added); state.Common.Add(added.Id);
            }
            page.UpdateDefinition(state.Json());
            Assert(page.Preview!.Rows.Last().TakeLast(4).SequenceEqual(new[] { "False", "0", "", "23.5" }), "零、布尔、空值和嵌套属性错误。");
            context.CsvSources.Remove("Global"); Assert(page.Error.Length > 0 && !page.SaveCommand.CanExecute(null), "已移除来源仍可导出。");
            try { Complete(() => page.ExportSampleToAsync(path + "-template-output.csv"), new Grid()); throw new Exception("应阻止导出"); }
            catch (InvalidOperationException) { }
        });
    }
    private static void TestCsvGroupedLayout()
    {
        WithTemplateFiles(path =>
        {
            var conditions = TemplateConditions(); var first = conditions.StationConditions[0]; first.SpectralCondition!.ConditionItems.RemoveAt(1);
            var second = conditions.StationConditions[1]; second.SpectralCondition!.ConditionItems.Add(new SingleConditionWithIth { Value = 100, IthEnable = true, Name = "相对阈值" });
            var context = new AppContext(path) { Condition = conditions }; var page = TemplatePage(context); var state = page.Definition;
            state.Metrics = ["CenterWavelength", "PeakPower"]; page.UpdateDefinition(state.Json());
            Assert(page.Snapshot().Columns.Count == 10 && page.Snapshot().Columns.Count(c => c.Value.TestKey == first.Id.ToString("D")) == 2, "未按各工位的独立点位展开 2 + 6 列。");
            Assert(page.Snapshot().Columns.Any(c => c.Header.EndsWith("ITH+100mA")), "ITH 表头错误。");
            state.ShowCondition = false; page.UpdateDefinition(state.Json());
            Assert(page.Snapshot().Columns.Any(c => c.Header == "N_WL2") && page.Snapshot().Columns.All(c => !c.Header.EndsWith("mA")), "条件开关没有整体移除条件及单位。");
            var key = CsvTemplateDefinition.Key(first.Id.ToString("D"), first.SpectralCondition.ConditionItems[0].PointId.ToString("D"), "CenterWavelength");
            state.Overrides[key] = new() { Header = "客户表头", Format = "1" }; state.ShowCondition = false; page.UpdateDefinition(state.Json());
            Assert(page.Snapshot().Columns.Any(c => c.Header == "客户表头" && c.Value.Format == "F1"), "命名规则覆盖了手工表头。");
            state.ShowCondition = true; state.Stations.Reverse(); page.UpdateDefinition(state.Json());
            Assert(page.Snapshot().Columns[2].Value.TestKey == second.Id.ToString("D"), "工位整体移动无效。");
            state.StationRules[first.Id.ToString("D")] = new() { Include = ["Ith"], Exclude = ["CenterWavelength", "PeakPower"] }; page.UpdateDefinition(state.Json());
            Assert(page.Snapshot().Columns.Count(c => c.Value.TestKey == first.Id.ToString("D")) == 1, "单独工位的指标调整影响错误。");
            var excluded = CsvTemplateDefinition.Key(second.Id.ToString("D"), second.SpectralCondition.ConditionItems[0].PointId.ToString("D"), "PeakPower");
            state.ExcludedColumns.Add(excluded); page.UpdateDefinition(state.Json()); Complete(page.SavePendingAsync, new Grid());
            var saved = page.CurrentJson; page = TemplatePage(context); Assert(page.CurrentJson == saved, "工位规则/排除列没有持久化。");
            ((CustomConditionItem)second.SpectralCondition.ConditionItems[0]).Value = 300; page.RefreshSources();
            Assert(page.Error.Contains("测试条件已变化") && !page.SaveCommand.CanExecute(null), "条件变化没有阻止旧模板输出。");
            state = page.Definition; state.StationSnapshots = CsvTemplateDefinition.Conditions(new(context.Condition)); page.UpdateDefinition(state.Json());
            Assert(page.Error == "", "同步条件后模板仍无效：" + page.Error);
            var before = page.CurrentJson; state.Metrics.Add("不存在的指标"); AssertThrows<System.IO.InvalidDataException>(() => page.ImportJson(state.Json().ToString()));
            Assert(page.CurrentJson == before, "非法指标破坏当前分组草稿。");
        });
    }

    private static void TestCsvExportNames()
    {
        var properties = new[] { typeof(ResultItem), typeof(OsaPoint) }.SelectMany(t => t.GetProperties()).ToArray();
        var metrics = CsvTemplateDefinition.AllMetrics;
        Assert(metrics.Length == properties.Count(p => p.IsDefined(typeof(ExportNameAttribute)))
            && metrics.All(m => properties.Single(p => p.Name == m.Id).GetCustomAttribute<ExportNameAttribute>()?.Name == m.ExportName),
            "可选指标和导出名称没有来自结果属性特性。");
        Assert(metrics.Single(m => m.Id == nameof(OsaPoint.CenterWavelength)).SelectionLabel == "中心波长（WL）"
            && metrics.Single(m => m.Id == nameof(ResultItem.SlopeEfficiency)).Unit == "W/A"
            && metrics.All(m => m.Id is not "Id" and not "PointId" and not "OsaPoints"), "指标描述、复合单位或可选属性范围错误。");
        AssertThrows<ArgumentException>(() => new ExportNameAttribute(" "));
        WithTemplateFiles(path =>
        {
            var conditions = TemplateConditions();
            conditions.StationConditions[1].SpectralCondition!.ConditionItems.Add(new SingleConditionWithIth { Value = 100, IthEnable = true });
            var context = new AppContext(path) { Condition = conditions }; var page = TemplatePage(context);
            page.ResultMetrics.Single(m => m.Key == nameof(ResultItem.SlopeEfficiency)).Selected = true;
            Assert(page.UseStationPrefix && page.Snapshot().Columns.Any(c => c.Header == "H_WL0_100mA" && c.Value.Path == "CenterWavelength")
                && page.Snapshot().Columns.Any(c => c.Header == "H_SE" && c.Value.Path == "Result.SlopeEfficiency"), "默认表头未采用特性名称或取值路径被改写。");
            var rows = page.Preview!.Rows.Skip(page.HeaderLine).SelectMany(r => r).ToArray();
            var bindings = page.Snapshot().Columns.Select(c => (c.Value.TestKey, c.Value.CollectionPath, c.Value.ItemKey, c.Value.Path)).ToArray();
            page.UseStationPrefix = false;
            Assert(page.Snapshot().Columns.Count(c => c.Header == "WL0_100mA") == 2 && page.Snapshot().Columns.Any(c => c.Header == "WL2_ITH+100mA")
                && page.Snapshot().Columns.Count(c => c.Header == "SE") == 2 && page.Error == "", "关闭前缀后未保留全部工位的列。");
            page.Undo(); Assert(page.UseStationPrefix, "前缀选项不能撤销。"); page.Redo(); Assert(!page.UseStationPrefix, "前缀选项不能重做。");
            page.Naming = "suffix"; Assert(page.Snapshot().Columns.Any(c => c.Header == "WL2_ITH+100mA"), "后缀模式关闭前缀后仍带工位名。");
            page.UseStationPrefix = true; Assert(page.Snapshot().Columns.Any(c => c.Header == "WL2_ITH+100mA_N"), "后缀模式未恢复工位名。");
            page.Naming = "label"; page.UseStationPrefix = false;
            Assert(page.Snapshot().Columns.Any(c => c.Header == "中心波长2_ITH+100mA"), "中文命名未应用前缀选项。");
            page.ShowCondition = false;
            Assert(page.Snapshot().Columns.Count(c => c.Header == "中心波长0") == 2 && page.Snapshot().Columns.Count(c => c.Header == "中心波长1") == 2
                && page.Snapshot().Columns.Count(c => c.Header == "中心波长2") == 1, "不带条件时丢失数组索引或留下多余分隔符。");
            Assert(rows.SequenceEqual(page.Preview!.Rows.Skip(page.HeaderLine).SelectMany(r => r))
                && bindings.SequenceEqual(page.Snapshot().Columns.Select(c => (c.Value.TestKey, c.Value.CollectionPath, c.Value.ItemKey, c.Value.Path))),
                "修改导出命名改变了绑定身份或实际数据。");
            var stationColumn = page.OutputColumns.First(c => c.Group != "common"); stationColumn.Header = "客户表头"; page.EndEdit();
            page.UseStationPrefix = true; page.Naming = "code"; page.UseStationPrefix = false;
            Assert(page.OutputColumns.Single(c => c.Key == stationColumn.Key).Header == "客户表头", "前缀选项覆盖了手工表头。");
            var saved = page.CurrentJson; Complete(page.SavePendingAsync, new Grid());
            Assert(!TemplatePage(context).UseStationPrefix, "保存重载丢失前缀选项。");
            var legacy = page.Definition.Json(); legacy.Remove("useStationPrefix"); page.ImportJson(legacy.ToString());
            Assert(page.UseStationPrefix, "旧版本模板缺少前缀选项时没有默认勾选。");
            page.ImportJson(saved); Assert(!page.UseStationPrefix, "导入模板丢失前缀选项。");
            Complete(() => page.ExportSampleToAsync(path + "-template-output.csv"), new Grid());
            Assert(System.IO.File.ReadAllText(path + "-template-output.csv") == page.CsvText, "表头设置的预览与实际导出不一致。");
        });
    }

    private static void TestCsvArrayHeaders()
    {
        var stationId = Guid.NewGuid().ToString("D");
        var points = Enumerable.Range(0, 5).Select(i => new CsvPointSnapshot
        {
            PointId = Guid.NewGuid().ToString("D"), IsPower = i is 2 or 3, Value = i == 4 ? 100 : 0, IthEnabled = i == 4
        }).ToList();
        var definition = new CsvTemplateDefinition
        {
            FileFields = [], Common = [], Blank = false, Stations = [stationId], Metrics = ["Ith", "CenterWavelength", "PeakPower"],
            StationSnapshots = [new() { StationId = stationId, Name = "高温", Code = "H", SpectralPoints = points }]
        };
        var template = definition.Compile();
        Assert(template.Columns.Where(c => c.Value.Path == "CenterWavelength").Select(c => c.Header).SequenceEqual(new[]
            { "H_WL0_0mA", "H_WL1_0mA", "H_WL2_0mW", "H_WL3_0mW", "H_WL4_ITH+100mA" }), "重复条件的索引没有从 0 开始跟在导出名后。");
        Assert(template.Columns.Any(c => c.Header == "H_PeakPower3_0mW") && template.Columns[0].Header == "H_Ith", "同一数组点指标索引不一致或单值被加索引。");
        var result = new ResultItem { Ith = 12, OsaPoints = points.Select((p, i) => new OsaPoint
            { PointId = Guid.Parse(p.PointId), CenterWavelength = 1550 + i, PeakPower = -10 + i }).Reverse().ToArray() };
        var records = new[] { new CsvAggregateRecord(null, new object[] { new { StationId = stationId, Result = result } }) };
        var exporter = new CsvExport();
        Assert(exporter.PreviewDocument(template, null, records).Rows.Last().SequenceEqual(new[]
            { "12.000", "1550.000", "-10.000", "1551.000", "-9.000", "1552.000", "-8.000", "1553.000", "-7.000", "1554.000", "-6.000" }),
            "结果数组乱序后按位置取值，导致表头与点位错配。");
        foreach (var units in new[] { false, true })
        {
            var legacy = definition.Json(); legacy["conditionUnits"] = units;
            var migrated = CsvTemplateDefinition.Parse(legacy);
            Assert(migrated.Json().Property("conditionUnits") is null && legacy.Property("conditionUnits") is not null
                && migrated.Compile().Columns.Select(c => c.Header).SequenceEqual(template.Columns.Select(c => c.Header)), "旧单位开关仍影响表头或导入修改了原 JSON。");
        }
        definition.PointSelections[stationId] = [points[1].PointId, points[4].PointId];
        definition.Orders[stationId] = [CsvTemplateDefinition.Key(stationId, points[4].PointId, "CenterWavelength")];
        definition.ShowCondition = false;
        template = definition.Compile();
        Assert(template.Columns.Select(c => c.Header).SequenceEqual(new[] { "H_WL4", "H_Ith", "H_WL1", "H_PeakPower1", "H_PeakPower4" }),
            "筛选点位、移动列或隐藏条件后索引被重新编号。");
        Assert(exporter.PreviewDocument(template, null, records).Rows.Last().SequenceEqual(new[] { "1554.000", "12.000", "1551.000", "-9.000", "-6.000" }),
            "重新排列输出列改变了数据绑定。");
        definition.UseStationPrefix = false;
        Assert(definition.Compile().Columns[0].Header == "WL4", "同时隐藏工位和条件时没有保留属性索引。");
        definition.ArrayStartIndex = 1;
        template = definition.Compile();
        Assert(template.Columns.Select(c => c.Header).SequenceEqual(new[] { "WL5", "Ith", "WL2", "PeakPower2", "PeakPower5" })
            && exporter.PreviewDocument(template, null, records).Rows.Last().SequenceEqual(new[] { "1554.000", "12.000", "1551.000", "-9.000", "-6.000" }),
            "数组起始索引未应用到已筛选点位，或改变了单值表头和数据绑定。");
        definition.ArrayStartIndex = int.MaxValue;
        Assert(definition.Compile().Columns[0].Header == "WL2147483651", "数组起始索引相加溢出。");
        definition.ArrayStartIndex = -1;
        AssertThrows<System.IO.InvalidDataException>(() => definition.Compile());
        WithTemplateFiles(path =>
        {
            var conditions = TemplateConditions(); var context = new AppContext(path) { Condition = conditions }; var page = TemplatePage(context);
            var configured = conditions.StationConditions[0].SpectralCondition!.ConditionItems;
            var originalFirstId = configured[0].PointId.ToString("D");
            (configured[0], configured[1]) = (configured[1], configured[0]); page.RefreshSources();
            Assert(page.NeedsSync && page.Error.Contains("测试条件已变化"), "配置点顺序改变未提示同步表头索引。");
            page.SynchronizeConditionsCommand.Execute(null);
            Assert(!page.NeedsSync && page.Error == "" && page.Snapshot().Columns.Any(c => c.Value.ItemKey == originalFirstId && c.Header == "H_WL1_100mA"),
                "同步配置顺序后表头索引与 PointId 不一致。");
            page.ArrayStartIndex = 10; page.EndEdit();
            Assert(page.OutputColumns.Any(c => c.Header == "H_WL11_100mA") && page.OutputColumns.Any(c => c.Header == "N_WL10_100mA"), "起始索引没有分别应用到所有工位。");
            var saved = page.CurrentJson;
            var oldTemplate = page.Definition.Json(); oldTemplate.Remove("arrayStartIndex"); page.ImportJson(oldTemplate.ToString());
            Assert(page.ArrayStartIndex == 0, "旧模板缺少数组起始索引时没有默认从 0 开始。");
            page.ImportJson(saved); Assert(page.ArrayStartIndex == 10, "导入模板丢失数组起始索引。");
            Complete(page.SavePendingAsync, new Grid());
            var reloaded = TemplatePage(context);
            Assert(reloaded.ArrayStartIndex == 10 && reloaded.Snapshot().Columns.Select(c => c.Header).SequenceEqual(page.Snapshot().Columns.Select(c => c.Header)), "保存重载丢失数组表头索引。");
            var customHeader = page.OutputColumns.First(c => c.Group != "common"); customHeader.Header = "客户表头"; page.EndEdit(); page.ArrayStartIndex = 1;
            Assert(customHeader.Header == "客户表头", "更改数组起始索引覆盖了手工表头。");
            Complete(() => page.ExportSampleToAsync(path + "-template-output.csv"), new Grid());
            Assert(System.IO.File.ReadAllText(path + "-template-output.csv") == page.CsvText, "修改数组起始索引后预览与导出不一致。");
        });
    }
}
