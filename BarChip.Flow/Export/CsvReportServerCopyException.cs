namespace BarChip.Flow.Export;

/// <summary>本机报告已保存，服务器副本写入失败。</summary>
public sealed class CsvReportServerCopyException(string localPath, string serverPath, Exception innerException)
    : IOException($"CSV 已保存到本机，但无法复制到服务器路径 {serverPath}。", innerException)
{
    public string LocalPath { get; } = localPath;
}
