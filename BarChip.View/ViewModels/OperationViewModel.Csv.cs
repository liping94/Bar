using BarChip.View.Services.Csv;
using BarChip.Common;
using BarChip.Common.Models.Csv;
using BarChip.Flow.Export;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.ViewModels.Operation;
using FileOperation.Csv;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
    /// <summary>任务启动时捕获公共参数。后续每根 Bar 只补充自己的编号和测试时间。</summary>
    private CsvFileInfo CaptureCsvFileInfo(ProcessCondition common) => new()
    {
        Product = common.OperationCondition.Product, Batch = common.OperationCondition.Batch,
        Wafer = common.OperationCondition.Wafer, Tester = AccountInfo.Instance.User?.EffectiveDisplayName,
        ModelName = _context.ActiveModel?.Name, ModelCode = _context.ActiveModel?.Code,
        SoftwareVersion = AppInfo.Instance.Version?.ToString()
    };

    private async Task<CsvDocumentTemplate> LoadCsvTemplateAsync(ProcessCondition common, CancellationToken cancellationToken)
    {
        var template = await _csvExporter.LoadTemplateAsync(cancellationToken);
        var definition = CsvTemplateDefinition.Parse(template.Designer
            ?? throw new InvalidOperationException("CSV 模板缺少编辑定义，请重新保存模板。"));
        var issue = definition.CheckSources(new CsvTemplateCatalog(common));
        if (!string.IsNullOrWhiteSpace(issue)) throw new InvalidOperationException(issue);
        return template;
    }

    /// <summary>
    /// 直接复用任务已写入的测量记录，不为 CSV 再维护一份 Chip 结果集合。
    /// 仅取本任务的工位，独立任务不借用其他任务或上次测试留下的结果。
    /// </summary>
    private static CsvReportData CreateCsvReport(OperationBarViewModel bar, IEnumerable<Guid> stationIds, CsvFileInfo file)
    {
        var ids = stationIds.ToArray();
        var records = bar.Chips.OrderBy(chip => chip.Number).Select(chip => new CsvChipRecord(
            new CsvChipInfo { ChipNumber = chip.Number, SlotNumber = bar.SlotNumber },
            ids.Select(id => new CsvStationResult(id, chip.Records.TryGetValue(id, out var record)
                ? record.Measurement.Result
                : throw new InvalidOperationException($"Chip {chip.Number} 缺少当前任务的工位结果。"))).ToArray()));
        return new CsvReportData(file, records);
    }
}
