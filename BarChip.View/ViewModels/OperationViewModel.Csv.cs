using BarChip.View.Services.Csv;
using BarChip.Common;
using BarChip.Common.Models.Csv;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Models;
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

    private async Task<CsvDocumentTemplate> LoadCsvTemplateAsync(ProcessCondition common, IReadOnlySet<Guid> participatingStations,
        CancellationToken cancellationToken)
    {
        var template = await _csvExporter.LoadTemplateAsync(cancellationToken);
        var definition = CsvTemplateDefinition.Parse(template.Designer
            ?? throw new InvalidOperationException("CSV 模板缺少编辑定义，请重新保存模板。"));
        definition.CaptureSources(CsvTemplateCatalog.DescribeStations(common, participatingStations));
        return definition.Compile();
    }
}
