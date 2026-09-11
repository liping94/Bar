using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FileOperation.Csv;

public interface ICsvExport
{
    Task ExportAsync(
        string filePath,
        string configFilePath,
        IEnumerable<object?> records,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default);

    Task ExportAggregateAsync(
        string filePath,
        string configFilePath,
        object? commonData,
        IEnumerable<object?> testResults,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string?>? headerConditions = null);

    Task ExportAggregateAsync(
        string filePath,
        string configFilePath,
        IEnumerable<CsvAggregateRecord> records,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string?>? headerConditions = null);
}
