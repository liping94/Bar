using System.IO;
using BarChip.Common.Models;
using BarChip.Language;
using FileOperation;

namespace BarChip.View.Store;

/// <summary>机台路径独立保存，报表只读取已经保存的目录。</summary>
public sealed class DataStorageSettingsStore(string storageKey)
{
    private static readonly char[] InvalidDirectoryCharacters = Path.GetInvalidFileNameChars().Except(['\\', '/']).ToArray();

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
        return normalized;
    }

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
        return settings with { LocalPath = local, ServerPath = server ?? "" };
    }
}
