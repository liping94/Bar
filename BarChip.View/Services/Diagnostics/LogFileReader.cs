using System.Buffers;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Serilog;

namespace BarChip.View.Services.Diagnostics;

public sealed record LogLocation(string Path, long Offset, int LineNumber)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>读取 Serilog 分卷的固定长度快照，并保留按字节定位详情所需的信息。</summary>
public sealed class LogFileReader(IEnumerable<(string Path, RollingInterval Interval)> files)
{
    private readonly FileSource[] _sources = files.Select(file => new FileSource(file.Path, file.Interval)).ToArray();

    public string DirectoryPath => _sources.FirstOrDefault()?.DirectoryPath ?? "";

    public string[] FindFiles(DateTime? from, DateTime? to) => _sources
        .SelectMany(source => source.FindFiles(from, to))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();

    private sealed class FileSource
    {
        private readonly string? _periodFormat;
        private readonly Regex _fileName;

        public FileSource(string path, RollingInterval interval)
        {
            DirectoryPath = Path.GetDirectoryName(path)!;
            _periodFormat = interval switch
            {
                RollingInterval.Year => "yyyy",
                RollingInterval.Month => "yyyyMM",
                RollingInterval.Day => "yyyyMMdd",
                RollingInterval.Hour => "yyyyMMddHH",
                RollingInterval.Minute => "yyyyMMddHHmm",
                _ => null
            };
            var prefix = Regex.Escape(Path.GetFileNameWithoutExtension(path));
            var extension = Regex.Escape(Path.GetExtension(path));
            // Serilog 将滚动周期和大小分卷编号插入扩展名前。
            var period = _periodFormat is null ? "" : $"([0-9]{{{_periodFormat.Length}}})";
            _fileName = new Regex($@"\A{prefix}{period}(?:_[0-9]{{3,}})?{extension}\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public string DirectoryPath { get; }

        public string[] FindFiles(DateTime? from, DateTime? to)
        {
            // 查询按事件的本机时间筛选，相邻日期的分卷也要读取。
            var firstPeriod = _periodFormat is not null && from is { } start && start.Date > DateTime.MinValue
                ? start.Date.AddDays(-1).ToString(_periodFormat, CultureInfo.InvariantCulture) : null;
            var lastPeriod = _periodFormat is not null && to is { } end && end.Date < DateTime.MaxValue.Date
                ? end.Date.AddDays(1).AddHours(23).AddMinutes(59).ToString(_periodFormat, CultureInfo.InvariantCulture) : null;
            try
            {
                return Directory.EnumerateFiles(DirectoryPath).Where(path =>
                {
                    var match = _fileName.Match(Path.GetFileName(path));
                    return match.Success
                        && (firstPeriod is null || string.CompareOrdinal(match.Groups[1].Value, firstPeriod) >= 0)
                        && (lastPeriod is null || string.CompareOrdinal(match.Groups[1].Value, lastPeriod) <= 0);
                }).ToArray();
            }
            catch (DirectoryNotFoundException) { return []; }
        }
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
