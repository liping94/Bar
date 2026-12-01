using BarChip.Common.Models;
using BarChip.Common.Models.Csv;
using FileOperation.Csv;

namespace BarChip.Flow.Export;

/// <summary>只保存服务依赖；模板和报告数据均由本次任务传入。</summary>
public sealed class CsvReportExporter(
    ICsvTemplateProvider templates,
    ICsvDocumentExport documents,
    Func<CancellationToken, Task<DataStorageSettings>>? readStorage = null) : ICsvReportExporter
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
        var storage = readStorage is null
            ? new DataStorageSettings()
            : await readStorage(cancellationToken).ConfigureAwait(false);
        // 独立任务和复测各生成自己的文件，不需要在单例服务中记录已经导出的 Bar。
        var fileName = $"Bar_{name[..Math.Min(name.Length, 60)]}_{Guid.NewGuid():N}.csv";
        var path = Path.Combine(storage.LocalPath, fileName);
        await documents.ExportDocumentAsync(path, template, data.Document, data.Rows, cancellationToken).ConfigureAwait(false);
        if (storage.ServerEnabled && !string.Equals(storage.LocalPath, storage.ServerPath, StringComparison.OrdinalIgnoreCase))
        {
            var serverPath = Path.Combine(storage.ServerPath, fileName);
            try
            {
                // 远程目录的打开和创建是同步文件系统操作，放到后台执行。
                await Task.Run(() => CopyToServerAsync(path, serverPath, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new CsvReportServerCopyException(path, serverPath, ex);
            }
        }
        return path;
    }

    private static async Task CopyToServerAsync(string localPath, string serverPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(serverPath)!);
        // 盘符映射和 UNC 路径可能指向刚写入的同一个文件。
        if (File.Exists(serverPath)) return;

        var temporary = serverPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var source = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 81920, FileOptions.Asynchronous))
            {
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, serverPath);
        }
        catch
        {
            // 复制中断时删除临时文件，保留原始异常和本机报告。
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
