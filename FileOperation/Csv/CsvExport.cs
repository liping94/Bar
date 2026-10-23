using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace FileOperation.Csv;

public class CsvExport : ICsvExport
{
    /// <summary>
    /// 使用与实际导出相同的校验和展开规则生成只读布局。
    /// testResultCount 为 null 表示普通导出，非负数表示聚合导出。
    /// </summary>
    public IReadOnlyList<CsvHeaderColumn> PreviewHeaders(
        CsvProfile profile,
        int? testResultCount = null,
        IReadOnlyDictionary<string, string?>? headerConditions = null)
    {
        var layout = testResultCount.HasValue
            ? CreateAggregateLayout(profile, testResultCount.Value, headerConditions)
            : CreateNormalLayout(profile);
        return Array.AsReadOnly(layout.Columns
            .Select(c => new CsvHeaderColumn(c.Header, c.PropertyName, c.TestResultIndex)).ToArray());
    }

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> FileLocks =
        new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

    public Task ExportAsync(
        string filePath,
        string configFilePath,
        IEnumerable<object?> records,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (records == null)
            throw new ArgumentNullException(nameof(records));

        var layout = CreateNormalLayout(LoadProfile(configFilePath));
        return WriteAsync(
            filePath,
            layout,
            records.Select(record => BuildRow(record, layout.Columns)),
            options,
            cancellationToken);
    }

    public Task ExportAggregateAsync(
        string filePath,
        string configFilePath,
        object? commonData,
        IEnumerable<object?> testResults,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string?>? headerConditions = null)
    {
        if (testResults == null)
            throw new ArgumentNullException(nameof(testResults));

        var resultArray = testResults.ToArray();
        var layout = CreateAggregateLayout(
            LoadProfile(configFilePath),
            resultArray.Length,
            headerConditions);
        return WriteAsync(
            filePath,
            layout,
            new[] { BuildAggregateRow(commonData, resultArray, layout.Columns) },
            options,
            cancellationToken);
    }

    public Task ExportAggregateAsync(
        string filePath,
        string configFilePath,
        IEnumerable<CsvAggregateRecord> records,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string?>? headerConditions = null)
    {
        if (records == null)
            throw new ArgumentNullException(nameof(records));

        var recordArray = records.ToArray();
        if (recordArray.Any(record => record == null))
            throw new ArgumentException("聚合记录不能为 null。", nameof(records));

        var resultCount = recordArray.Length == 0 ? 0 : recordArray[0].TestResults.Count;
        if (recordArray.Any(record => record.TestResults.Count != resultCount))
        {
            throw new ArgumentException(
                "批量聚合导出的每条记录必须包含相同数量的测试结果。",
                nameof(records));
        }

        var layout = CreateAggregateLayout(
            LoadProfile(configFilePath),
            resultCount,
            headerConditions);
        return WriteAsync(
            filePath,
            layout,
            recordArray.Select(record =>
                BuildAggregateRow(record.CommonData, record.TestResults, layout.Columns)),
            options,
            cancellationToken);
    }

    private static CsvProfile LoadProfile(string configFilePath)
    {
        if (string.IsNullOrWhiteSpace(configFilePath))
            throw new ArgumentException("CSV 配置文件路径不能为空。", nameof(configFilePath));

        var fullPath = Path.GetFullPath(configFilePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"未找到 CSV 配置文件 '{fullPath}'。", fullPath);

        CsvProfile? profile;
        try
        {
            var json = File.ReadAllText(fullPath, Encoding.UTF8);
            profile = JsonConvert.DeserializeObject<CsvProfile>(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"CSV 配置文件 '{fullPath}' 不是有效的 JSON。", exception);
        }

        if (profile == null)
            throw new InvalidDataException($"CSV 配置文件 '{fullPath}' 未包含有效配置对象。");

        try
        {
            return ValidateProfile(profile);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException(
                $"CSV 配置文件 '{fullPath}' 内容无效：{exception.Message}", exception);
        }
    }

    private static CsvLayout CreateNormalLayout(CsvProfile profile)
    {
        var validatedProfile = ValidateProfile(profile);
        if (validatedProfile.Items.Any(item => item.Side))
        {
            throw new InvalidOperationException(
                "普通 CSV 导出不能包含 side 为 true 的字段。");
        }

        return new CsvLayout(
            validatedProfile.SplitChar[0],
            validatedProfile.Items
                .Select(item => new CsvColumn(item.ColumnName, item.PropertyName, null))
                .ToArray());
    }

    private static CsvLayout CreateAggregateLayout(
        CsvProfile profile,
        int testResultCount,
        IReadOnlyDictionary<string, string?>? headerConditions)
    {
        var validatedProfile = ValidateProfile(profile);
        var configuredPrefixes = validatedProfile.Prefix;
        if (testResultCount < 0)
            throw new ArgumentOutOfRangeException(nameof(testResultCount));
        if (validatedProfile.Items.Any(item => item.Side) &&
            testResultCount > 0 &&
            configuredPrefixes.Length == 0)
        {
            throw new InvalidOperationException(
                "CSV 配置包含 side 为 true 的字段，但 prefix 为空。");
        }

        var columns = new List<CsvColumn>();
        var itemIndex = 0;
        while (itemIndex < validatedProfile.Items.Count)
        {
            var item = validatedProfile.Items[itemIndex];
            if (!item.Side)
            {
                columns.Add(new CsvColumn(item.ColumnName, item.PropertyName, null));
                itemIndex++;
                continue;
            }

            // Expand only this contiguous side block before continuing with later common columns.
            var blockStart = itemIndex;
            while (itemIndex < validatedProfile.Items.Count && validatedProfile.Items[itemIndex].Side)
                itemIndex++;

            for (var resultIndex = 0; resultIndex < testResultCount; resultIndex++)
            {
                var prefix = configuredPrefixes[Math.Min(resultIndex, configuredPrefixes.Length - 1)];
                for (var blockItemIndex = blockStart; blockItemIndex < itemIndex; blockItemIndex++)
                {
                    var blockItem = validatedProfile.Items[blockItemIndex];
                    var condition = GetHeaderCondition(
                        headerConditions,
                        resultIndex,
                        blockItem.ColumnName);
                    var header = prefix + validatedProfile.HeaderJoinChar + blockItem.ColumnName;
                    if (condition != null)
                        header += validatedProfile.HeaderJoinChar + condition;
                    columns.Add(new CsvColumn(
                        header,
                        blockItem.PropertyName,
                        resultIndex));
                }
            }
        }

        return new CsvLayout(validatedProfile.SplitChar[0], columns.ToArray());
    }

    private static string? GetHeaderCondition(
        IReadOnlyDictionary<string, string?>? headerConditions,
        int testResultIndex,
        string columnName)
    {
        if (headerConditions == null ||
            !headerConditions.TryGetValue(testResultIndex + ":" + columnName, out var condition) ||
            condition == null)
        {
            return null;
        }

        if (condition.IndexOfAny(new[] { '\r', '\n' }) >= 0)
        {
            throw new ArgumentException(
                $"表头条件 '{testResultIndex}:{columnName}' 不能包含换行符。",
                nameof(headerConditions));
        }

        var normalizedCondition = condition.Trim();
        return normalizedCondition.Length == 0 ? null : normalizedCondition;
    }

    private static CsvProfile ValidateProfile(CsvProfile? profile)
    {
        if (profile == null)
            throw new ArgumentNullException(nameof(profile));
        if (string.IsNullOrEmpty(profile.SplitChar) || profile.SplitChar.Length != 1)
            throw new ArgumentException("splitChar 必须是单个字符。", nameof(profile));
        if (profile.SplitChar[0] == '"' || profile.SplitChar[0] == '\r' || profile.SplitChar[0] == '\n')
            throw new ArgumentException("splitChar 不能是引号或换行符。", nameof(profile));
        if (string.IsNullOrEmpty(profile.HeaderJoinChar) ||
            profile.HeaderJoinChar.IndexOfAny(new[] { '\r', '\n' }) >= 0)
        {
            throw new ArgumentException("headerJoinChar 不能为空且不能包含换行符。", nameof(profile));
        }
        if (profile.Items == null || profile.Items.Count == 0)
            throw new ArgumentException("items 至少需要配置一个列。", nameof(profile));
        if (profile.Prefix == null)
            throw new ArgumentException("prefix 不能为 null。", nameof(profile));

        var prefixSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prefix in profile.Prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix))
                throw new ArgumentException("prefix 不能包含空值。", nameof(profile));
            if (!prefixSet.Add(prefix))
                throw new ArgumentException($"prefix '{prefix}' 重复。", nameof(profile));
        }

        foreach (var item in profile.Items)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ColumnName))
                throw new ArgumentException("每个 item 都必须配置 columnName。", nameof(profile));
            if (item.ColumnName.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new ArgumentException("columnName 不能包含换行符。", nameof(profile));
            if (string.IsNullOrWhiteSpace(item.PropertyName))
                throw new ArgumentException($"列 '{item.ColumnName}' 必须配置 propertyName。", nameof(profile));
        }

        return profile;
    }

    private static string[] BuildRow(object? record, IReadOnlyList<CsvColumn> columns)
    {
        var row = new string[columns.Count];
        for (var index = 0; index < columns.Count; index++)
            row[index] = FormatValue(GetPropertyValue(record, columns[index]));
        return row;
    }

    private static string[] BuildAggregateRow(
        object? commonData,
        IReadOnlyList<object?> testResults,
        IReadOnlyList<CsvColumn> columns)
    {
        var row = new string[columns.Count];
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            object? source = commonData;
            if (column.TestResultIndex != null)
                source = testResults[column.TestResultIndex.Value];

            row[index] = FormatValue(GetPropertyValue(source, column));
        }

        return row;
    }

    private static object? GetPropertyValue(object? source, CsvColumn column)
    {
        if (source == null)
            return null;

        object? current = source;
        foreach (var segment in column.PropertyName.Split('.'))
        {
            if (current == null)
                return null;

            var property = current.GetType().GetProperty(
                segment,
                BindingFlags.Instance | BindingFlags.Public);
            if (property == null || !property.CanRead || property.GetIndexParameters().Length != 0)
            {
                throw new InvalidOperationException(
                    $"CSV 列 '{column.Header}' 的属性路径 '{column.PropertyName}' 在类型 " +
                    $"'{current.GetType().FullName}' 中不存在或不可读取。");
            }

            current = property.GetValue(current, null);
        }

        return current;
    }

    private static string FormatValue(object? value)
    {
        if (value == null)
            return string.Empty;
        if (value is IFormattable formattable)
            return formattable.ToString(null, CultureInfo.InvariantCulture);
        return value.ToString() ?? string.Empty;
    }

    private static async Task WriteAsync(
        string filePath,
        CsvLayout layout,
        IEnumerable<string[]> rows,
        CsvWriteOptions? options,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("文件路径不能为空。", nameof(filePath));

        var fullPath = Path.GetFullPath(filePath);
        var directoryPath = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directoryPath))
            Directory.CreateDirectory(directoryPath);

        var fileLock = FileLocks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));
        await fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var append = options?.Append == true;
            var header = layout.Columns.Select(column => column.Header).ToArray();
            var writeHeader = true;
            var mode = FileMode.Create;

            if (append && File.Exists(fullPath))
            {
                var existingHeader = ReadHeader(fullPath, layout.Delimiter);
                if (existingHeader != null)
                {
                    if (!existingHeader.SequenceEqual(header, StringComparer.Ordinal))
                    {
                        throw new InvalidOperationException(
                            $"CSV 文件 '{fullPath}' 的表头与当前配置不一致，不能追加写入。");
                    }

                    writeHeader = false;
                    mode = FileMode.Append;
                }
            }

            using (var stream = new FileStream(fullPath, mode, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
            {
                if (writeHeader)
                    await WriteRecordAsync(writer, header, layout.Delimiter, cancellationToken).ConfigureAwait(false);

                foreach (var row in rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await WriteRecordAsync(writer, row, layout.Delimiter, cancellationToken).ConfigureAwait(false);
                }

                await writer.FlushAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            fileLock.Release();
        }
    }

    private static string[]? ReadHeader(string filePath, char delimiter)
    {
        using (var reader = new StreamReader(filePath, Encoding.UTF8, true))
        {
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                    return ParseRecord(line, delimiter);
            }
        }

        return null;
    }

    private static async Task WriteRecordAsync(
        StreamWriter writer,
        IEnumerable<string> values,
        char delimiter,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var record = string.Join(delimiter.ToString(), values.Select(value => Escape(value, delimiter)));
        await writer.WriteLineAsync(record).ConfigureAwait(false);
    }

    private static string Escape(string value, char delimiter)
    {
        if (value.IndexOfAny(new[] { delimiter, '"', '\r', '\n' }) < 0)
            return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string[] ParseRecord(string line, char delimiter)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '"')
            {
                if (inQuotes && index + 1 < line.Length && line[index + 1] == '"')
                {
                    current.Append('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (character == delimiter && !inQuotes)
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(character);
            }
        }

        if (inQuotes)
            throw new InvalidOperationException("已有 CSV 文件的表头包含未闭合的引号。");

        values.Add(current.ToString());
        return values.ToArray();
    }

    private sealed class CsvLayout
    {
        public CsvLayout(char delimiter, CsvColumn[] columns)
        {
            Delimiter = delimiter;
            Columns = columns;
        }

        public char Delimiter { get; }

        public CsvColumn[] Columns { get; }
    }

    private sealed class CsvColumn
    {
        public CsvColumn(string header, string propertyName, int? testResultIndex)
        {
            Header = header;
            PropertyName = propertyName;
            TestResultIndex = testResultIndex;
        }

        public string Header { get; }

        public string PropertyName { get; }

        public int? TestResultIndex { get; }
    }
}
