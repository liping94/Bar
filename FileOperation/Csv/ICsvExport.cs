using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FileOperation.Csv;

public interface ICsvExport
{
    /// <summary>
    /// 将普通记录按字段配置写入 CSV 文件。
    /// </summary>
    /// <param name="filePath">文件完整路径。</param>
    /// <param name="configFilePath">配置文件路径。</param>
    /// <param name="records">测试记录集合。</param>
    /// <param name="options">配置选项。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task ExportAsync(
        string filePath,
        string configFilePath,
        IEnumerable<object?> records,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 将多工位聚合记录按配置写入 CSV 文件。
    /// </summary>
    /// <param name="filePath">文件完整路径。</param>
    /// <param name="configFilePath">配置文件路径。</param>
    /// <param name="commonData">数据行的公共值。</param>
    /// <param name="testResults">工位测试结果集合。</param>
    /// <param name="options">配置选项。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <param name="headerConditions">各列使用的条件说明。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task ExportAggregateAsync(
        string filePath,
        string configFilePath,
        object? commonData,
        IEnumerable<object?> testResults,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string?>? headerConditions = null);

    /// <summary>
    /// 将多工位聚合记录按配置写入 CSV 文件。
    /// </summary>
    /// <param name="filePath">文件完整路径。</param>
    /// <param name="configFilePath">配置文件路径。</param>
    /// <param name="records">测试记录集合。</param>
    /// <param name="options">配置选项。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <param name="headerConditions">各列使用的条件说明。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task ExportAggregateAsync(
        string filePath,
        string configFilePath,
        IEnumerable<CsvAggregateRecord> records,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string?>? headerConditions = null);
}
