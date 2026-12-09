using System.IO;
using BarChip.Common.Models;
using BarChip.Language;
using FileOperation;

namespace BarChip.View.Store;

/// <summary>数据存储配置变更事件参数。</summary>
public sealed class DataStorageSettingsChangedEventArgs(DataStorageSettings settings) : EventArgs
{
    public DataStorageSettings Settings { get; } = settings;
}

/// <summary>机台路径与生产数据保留配置独立保存，变更后通知订阅视图刷新。</summary>
public sealed class DataStorageSettingsStore(string storageKey)
{
    private static readonly char[] InvalidDirectoryCharacters = Path.GetInvalidFileNameChars().Except(['\\', '/']).ToArray();

    /// <summary>配置成功保存后触发，用于保持多个设置入口同步。</summary>
    public event EventHandler<DataStorageSettingsChangedEventArgs>? SettingsSaved;

    public async Task<DataStorageSettings> ReadAsync(CancellationToken cancellationToken = default)
    {
        var settings = await LocalStorage.Instance.GetAsync<DataStorageSettings>(
            storageKey, token: cancellationToken).ConfigureAwait(false);
        return Normalize(settings ?? new DataStorageSettings());
    }

    internal async Task<DataStorageSettings> SaveAsync(DataStorageSettings settings)
    {
        var normalized = Normalize(settings);
        await LocalStorage.Instance.WriteAsync(storageKey, normalized).ConfigureAwait(false);
        SettingsSaved?.Invoke(this, new DataStorageSettingsChangedEventArgs(normalized));
        return normalized;
    }

    /// <summary>校验生产数据保留天数是否为 0（永久保留）或 1~3650 天。</summary>
    internal static bool IsValidRetentionDays(int days)
        => days == 0 || days is >= 1 and <= DataStorageSettings.MaximumProductionRetentionDays;

    internal static string? NormalizeDirectory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var path = value.Trim();
        if (!Path.IsPathFullyQualified(path))
            return null;

        try
        {
            var fullPath = Path.GetFullPath(path);
            var root = Path.GetPathRoot(fullPath)!;
            if (fullPath.IndexOfAny(InvalidDirectoryCharacters, root.Length) >= 0)
                return null;
            return Path.TrimEndingDirectorySeparator(fullPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static DataStorageSettings Normalize(DataStorageSettings settings)
    {
        var local = NormalizeDirectory(settings.LocalPath);
        var server = settings.ServerEnabled ? NormalizeDirectory(settings.ServerPath) : settings.ServerPath?.Trim();
        if (local is null || settings.ServerEnabled && server is null)
            throw new InvalidDataException(LangService.Instance.GetValue("DataStorageInvalidSettings"));
        if (!IsValidRetentionDays(settings.ProductionRetentionDays))
            throw new InvalidDataException(LangService.Instance.GetValue("DataStorageRetentionDaysInvalid"));
        var pathTemplates = FilePathTemplateEngine.NormalizeAndValidateEntries(settings.PathTemplates);
        return settings with { LocalPath = local, ServerPath = server ?? "", PathTemplates = pathTemplates };
    }
}
