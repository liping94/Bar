using System.Buffers;
using System.Globalization;
using System.IO;

namespace BarChip.View.Services.Diagnostics;

public sealed record LogLocation(string Path, long Offset, int LineNumber)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>读取 Serilog 分卷的固定长度快照，并保留按字节定位详情所需的信息。</summary>
public sealed class LogFileReader(string directory)
{
    public string DirectoryPath { get; } = directory;

    public string[] FindFiles(DateTime? from, DateTime? to)
    {
        try
        {
            return Directory.EnumerateFiles(DirectoryPath, "AppLog-*.log")
                .Where(path => MatchesDate(path, from, to))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (DirectoryNotFoundException) { return []; }
    }

    private static bool MatchesDate(string path, DateTime? from, DateTime? to)
    {
        var name = Path.GetFileNameWithoutExtension(path).AsSpan();
        if (name.Length < 15 || !name.StartsWith("AppLog-", StringComparison.OrdinalIgnoreCase)
            || !DateTime.TryParseExact(name.Slice(7, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return false;
        // 时间戳统一按本机日期显示。时区变化后，跨日事件可能落在相邻分卷。
        return (from is null || (day - from.Value.Date).Days >= -1) && (to is null || (day - to.Value.Date).Days <= 1);
    }

    /// <remarks>消费者须在迭代前处理当前块，下一次迭代可能重用缓冲区。</remarks>
    internal static IEnumerable<(LogLocation Location, ReadOnlyMemory<byte> Json)> ReadLines(
        string path, CancellationToken token, bool allowUnterminated, long offset = 0, int lineNumber = 1)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var remaining = stream.Length - offset;
        stream.Position = offset;
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        using var pending = new MemoryStream();
        try
        {
            // 读取开始时固定长度。写入端继续追加时，本次查询不会追着文件增长。
            while (remaining > 0)
            {
                token.ThrowIfCancellationRequested();
                var count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (count == 0) break;
                remaining -= count;
                var start = 0;
                while (start < count)
                {
                    token.ThrowIfCancellationRequested();
                    var newline = Array.IndexOf(buffer, (byte)'\n', start, count - start);
                    if (newline < 0)
                    {
                        pending.Write(buffer, start, count - start);
                        break;
                    }

                    ReadOnlyMemory<byte> line;
                    var length = newline - start;
                    if (pending.Length == 0) line = buffer.AsMemory(start, length);
                    else
                    {
                        pending.Write(buffer, start, length);
                        line = pending.GetBuffer().AsMemory(0, (int)pending.Length);
                    }
                    yield return (new(path, offset, lineNumber++), Trim(line, offset));
                    offset += line.Length + 1;
                    pending.SetLength(0);
                    start = newline + 1;
                }
            }
            if (allowUnterminated && pending.Length != 0)
                yield return (new(path, offset, lineNumber), Trim(pending.GetBuffer().AsMemory(0, (int)pending.Length), offset));
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static ReadOnlyMemory<byte> Trim(ReadOnlyMemory<byte> line, long offset)
    {
        if (offset == 0 && line.Span.StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) line = line[3..];
        if (!line.IsEmpty && line.Span[^1] == '\r') line = line[..^1];
        return line;
    }
}
