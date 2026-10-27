using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FileOperation.Csv;

/// <summary>
/// 提供完整 CSV 文件模板的预览和导出接口。
/// </summary>
public interface ICsvDocumentExport
{
    /// <summary>
    /// 按与导出相同的规则生成 CSV 文本预览。
    /// </summary>
    /// <param name="template">CSV 文件模板。</param>
    /// <param name="documentData">文件级公共数据。</param>
    /// <param name="records">测试记录集合。</param>
    /// <returns>使用模板解析器生成的完整 CSV 预览。</returns>
    CsvDocumentPreview PreviewDocument(CsvDocumentTemplate template, object? documentData,
        IEnumerable<CsvAggregateRecord> records);
    /// <summary>
    /// 按文件模板生成完整 CSV 内容并原子替换目标文件。
    /// </summary>
    /// <param name="filePath">文件完整路径。</param>
    /// <param name="template">CSV 文件模板。</param>
    /// <param name="documentData">文件级公共数据。</param>
    /// <param name="records">测试记录集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task ExportDocumentAsync(string filePath, CsvDocumentTemplate template, object? documentData,
        IEnumerable<CsvAggregateRecord> records, CancellationToken cancellationToken = default);
}
