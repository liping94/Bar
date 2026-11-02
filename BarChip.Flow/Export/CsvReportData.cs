using System.Collections.ObjectModel;
using BarChip.Common.Models.Csv;
using FileOperation.Csv;

namespace BarChip.Flow.Export;

/// <summary>
/// 将公共模型转换成 CSV 导出器输入，并捕获一根 Bar 的结果快照。
/// Action 和界面预览共用此入口，不依赖 View、当前账号或页面状态。
/// </summary>
public sealed class CsvReportData
{
    public IReadOnlyDictionary<string, object?> Document { get; }
    public IReadOnlyList<CsvAggregateRecord> Rows { get; }

    public CsvReportData(CsvFileInfo file, IEnumerable<CsvChipRecord> records)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(records);
        Document = CaptureFields(file, perChip: false);
        var chips = new HashSet<int>();
        var rows = new List<CsvAggregateRecord>();
        foreach (var record in records)
        {
            ArgumentNullException.ThrowIfNull(record);
            if (record.Chip is null || record.Chip.ChipNumber < 1 || !chips.Add(record.Chip.ChipNumber))
                throw new InvalidDataException("Chip 编号必须大于零，且同一文件中不能重复。");
            if (record.TestResults is null)
                throw new InvalidDataException("每颗 Chip 的工位身份不能为空或重复，且必须提供测试结果。");
            var stations = new HashSet<Guid>();
            var tests = new List<object>();
            foreach (var result in record.TestResults)
            {
                if (result is null || result.StationId == Guid.Empty || !stations.Add(result.StationId) || result.Result is null)
                    throw new InvalidDataException("每颗 Chip 的工位身份不能为空或重复，且必须提供测试结果。");
                // 真实结果按 ResultItem 自身的快照规则复制，避免下一颗测试改写当前文件。
                tests.Add(new CsvStationResult(result.StationId, result.Result.Snapshot()));
            }
            // 行公共属性同样由字段目录复制。新增 CsvChipInfo 属性无需再手改一份复制清单。
            var common = CaptureFields(record.Chip, perChip: true);
            rows.Add(new CsvAggregateRecord(common, tests));
        }
        Rows = rows.AsReadOnly();
    }

    // 公共字段和左侧可选项读取同一份 Common 元数据，新增属性无需维护第二份复制清单。
    private static IReadOnlyDictionary<string, object?> CaptureFields(object value, bool perChip) =>
        new ReadOnlyDictionary<string, object?>(CsvFieldMetadata.Fields.Where(field => field.PerChip == perChip)
            .ToDictionary(field => field.Id, field => field.Property.GetValue(value), StringComparer.Ordinal));
}
