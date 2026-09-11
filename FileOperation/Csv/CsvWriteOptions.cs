namespace FileOperation.Csv;

/// <summary>
/// 控制 CSV 文件的写入方式。
/// </summary>
public sealed class CsvWriteOptions
{
    /// <summary>
    /// 为 true 时向已有文件追加数据；否则覆盖文件。
    /// </summary>
    public bool Append { get; set; }
}
