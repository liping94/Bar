using Newtonsoft.Json;

namespace BarChip.Common.Models;

/// <summary>机台生成数据文件时使用的本机目录、可选服务器目录、生产数据保留天数与自定义文件路径表。</summary>
public sealed record DataStorageSettings
{
    public const int DefaultProductionRetentionDays = 90;
    public const int MaximumProductionRetentionDays = 3650;

    private static readonly string DefaultLocalPath = Path.GetFullPath(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PSS BAR", "Reports"));

    public string LocalPath { get; init; } = DefaultLocalPath;

    public bool ServerEnabled { get; init; }
    public string ServerPath { get; init; } = "";

    /// <summary>生产统计与测试记录在本地数据库中的保留天数；0 表示永久保留，其余有效范围为 1~3650 天。</summary>
    public int ProductionRetentionDays { get; init; } = DefaultProductionRetentionDays;

    private FilePathEntry[] _pathTemplates = Array.Empty<FilePathEntry>();

    /// <summary>供 Action、脚本和导出服务按 Key 读取的自定义路径模板列表。</summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public IReadOnlyList<FilePathEntry> PathTemplates
    {
        get => _pathTemplates;
        init => _pathTemplates = value is null ? Array.Empty<FilePathEntry>() : value is FilePathEntry[] arr ? arr : value.ToArray();
    }

    /// <summary>按 Key（忽略首尾空白与大小写）查找自定义路径条目；未找到返回 null。</summary>
    public FilePathEntry? FindPathTemplate(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || PathTemplates is null)
            return null;
        var trimmed = key.Trim();
        return PathTemplates.FirstOrDefault(entry =>
            string.Equals(entry.Key, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>按 Key 获取自定义路径条目；未找到时抛出 <see cref="KeyNotFoundException"/>。</summary>
    public FilePathEntry GetPathTemplate(string key)
        => FindPathTemplate(key)
           ?? throw new KeyNotFoundException($"未找到 Key 为“{key}”的自定义文件路径配置。");

    public bool Equals(DataStorageSettings? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return string.Equals(LocalPath, other.LocalPath, StringComparison.Ordinal)
            && ServerEnabled == other.ServerEnabled
            && string.Equals(ServerPath, other.ServerPath, StringComparison.Ordinal)
            && ProductionRetentionDays == other.ProductionRetentionDays
            && (PathTemplates ?? Array.Empty<FilePathEntry>()).SequenceEqual(other.PathTemplates ?? Array.Empty<FilePathEntry>());
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(LocalPath, StringComparer.Ordinal);
        hash.Add(ServerEnabled);
        hash.Add(ServerPath, StringComparer.Ordinal);
        hash.Add(ProductionRetentionDays);
        if (PathTemplates is not null)
        {
            foreach (var entry in PathTemplates)
                hash.Add(entry);
        }
        return hash.ToHashCode();
    }
}
