using BarChip.Common.Models;
using BarChip.Common.Models.Csv;
using BarChip.Flow.Operation;

namespace BarChip.Flow.Export;

/// <summary>后台服务按 Key 读取与解析系统配置中的自定义文件路径。</summary>
public interface IFilePathTemplateService
{
    Task<FilePathEntry?> FindEntryAsync(string key, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FilePathEntry>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<string> ResolveAsync(
        string key,
        OperationRunData data,
        int? actionIndex = null,
        IReadOnlyDictionary<string, object?>? extras = null,
        bool applyConflictPolicy = true,
        bool ensureDirectory = false,
        CancellationToken cancellationToken = default);

    Task<string> ResolveAsync(
        string key,
        CsvFileInfo fileInfo,
        CsvChipInfo? chipInfo = null,
        string? stationName = null,
        string? stationPrefix = null,
        IReadOnlyDictionary<string, object?>? extras = null,
        bool applyConflictPolicy = true,
        bool ensureDirectory = false,
        CancellationToken cancellationToken = default);

    Task<string> ResolveAsync(
        string key,
        IReadOnlyDictionary<string, object?> values,
        bool applyConflictPolicy = true,
        bool ensureDirectory = false,
        CancellationToken cancellationToken = default);
}

/// <summary>从数据存储配置读取自定义路径表并结合运行时字段解析落盘路径。</summary>
public sealed class FilePathTemplateService(Func<CancellationToken, Task<DataStorageSettings>> readStorage) : IFilePathTemplateService
{
    private readonly Func<CancellationToken, Task<DataStorageSettings>> _readStorage =
        readStorage ?? throw new ArgumentNullException(nameof(readStorage));

    public async Task<FilePathEntry?> FindEntryAsync(string key, CancellationToken cancellationToken = default)
    {
        var storage = await _readStorage(cancellationToken).ConfigureAwait(false);
        return storage.FindPathTemplate(key);
    }

    public async Task<IReadOnlyList<FilePathEntry>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var storage = await _readStorage(cancellationToken).ConfigureAwait(false);
        return storage.PathTemplates ?? Array.Empty<FilePathEntry>();
    }

    public async Task<string> ResolveAsync(
        string key,
        OperationRunData data,
        int? actionIndex = null,
        IReadOnlyDictionary<string, object?>? extras = null,
        bool applyConflictPolicy = true,
        bool ensureDirectory = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        var values = data.BuildPathValues(actionIndex, extras);
        return await ResolveAsync(key, values, applyConflictPolicy, ensureDirectory, cancellationToken).ConfigureAwait(false);
    }

    public Task<string> ResolveAsync(
        string key,
        CsvFileInfo fileInfo,
        CsvChipInfo? chipInfo = null,
        string? stationName = null,
        string? stationPrefix = null,
        IReadOnlyDictionary<string, object?>? extras = null,
        bool applyConflictPolicy = true,
        bool ensureDirectory = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileInfo);
        var values = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["common|BarId"] = fileInfo.BarId,
            ["common|BarName"] = fileInfo.BarName,
            ["common|Product"] = fileInfo.Product,
            ["common|Batch"] = fileInfo.Batch,
            ["common|Wafer"] = fileInfo.Wafer,
            ["common|Tester"] = fileInfo.Tester,
            ["common|TestStartTime"] = fileInfo.TestStartTime,
            ["common|TestEndTime"] = fileInfo.TestEndTime,
            ["common|ExportTime"] = fileInfo.ExportTime ?? DateTimeOffset.Now,
            ["common|ModelName"] = fileInfo.ModelName,
            ["common|ModelCode"] = fileInfo.ModelCode,
            ["common|SoftwareVersion"] = fileInfo.SoftwareVersion,
            ["station|Name"] = stationName,
            ["station|Prefix"] = stationPrefix
        };

        if (chipInfo is not null)
        {
            values["chip|ChipNumber"] = chipInfo.ChipNumber;
            values["chip|SlotNumber"] = chipInfo.SlotNumber;
        }

        if (extras is not null)
        {
            foreach (var pair in extras)
                values[pair.Key] = pair.Value;
        }

        return ResolveAsync(key, values, applyConflictPolicy, ensureDirectory, cancellationToken);
    }

    public async Task<string> ResolveAsync(
        string key,
        IReadOnlyDictionary<string, object?> values,
        bool applyConflictPolicy = true,
        bool ensureDirectory = false,
        CancellationToken cancellationToken = default)
    {
        var storage = await _readStorage(cancellationToken).ConfigureAwait(false);
        return FilePathTemplateEngine.ResolvePath(storage, key, values, applyConflictPolicy, ensureDirectory);
    }
}
