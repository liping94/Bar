using BarChip.Common.Models.Csv;
using FileOperation.Csv;

namespace BarChip.Flow.Export;

/// <summary>只保存服务依赖；模板和报告数据均由本次任务传入。</summary>
public sealed class CsvReportExporter(ICsvTemplateProvider templates, ICsvDocumentExport documents) : ICsvReportExporter
{
    public async Task<CsvDocumentTemplate> LoadTemplateAsync(CancellationToken cancellationToken = default) =>
        await templates.LoadAsync(cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException("请先在当前型号的模板配置页面保存 CSV 模板。");

    /// <summary>一次调用输出一份完整报告，不维护工位完成状态、导出请求或结果缓存。</summary>
    public async Task<string> ExportAsync(CsvDocumentTemplate template, CsvReportData data,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var name = Convert.ToString(data.Document.GetValueOrDefault(nameof(CsvFileInfo.BarName)));
        if (string.IsNullOrWhiteSpace(name)) name = "Report";
        name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PSS BAR", "Reports");
        // 独立任务和复测各生成自己的文件，不需要在单例服务中记录已经导出的 Bar。
        var path = Path.Combine(directory, $"Bar_{name[..Math.Min(name.Length, 60)]}_{Guid.NewGuid():N}.csv");
        await documents.ExportDocumentAsync(path, template, data.Document, data.Rows, cancellationToken).ConfigureAwait(false);
        return path;
    }
}