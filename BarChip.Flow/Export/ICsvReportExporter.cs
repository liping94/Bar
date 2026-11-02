using FileOperation.Csv;

namespace BarChip.Flow.Export;

/// <summary>无状态报告服务：读取模板，或将调用方提供的完整数据写入 CSV。</summary>
public interface ICsvReportExporter
{
    Task<CsvDocumentTemplate> LoadTemplateAsync(CancellationToken cancellationToken = default);
    Task<string> ExportAsync(CsvDocumentTemplate template, CsvReportData data, CancellationToken cancellationToken = default);
}
