namespace BarChip.Common.Models;

/// <summary>机台生成数据文件时使用的本机目录和可选服务器目录。</summary>
public sealed record DataStorageSettings
{
    private static readonly string DefaultLocalPath = Path.GetFullPath(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PSS BAR", "Reports"));

    public string LocalPath { get; init; } = DefaultLocalPath;

    public bool ServerEnabled { get; init; }
    public string ServerPath { get; init; } = "";
}
