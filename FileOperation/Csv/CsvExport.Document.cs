using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FileOperation.Csv;

public partial class CsvExport
{
    /// <summary>
    /// 检查 CSV 文件模板的结构及全部取值绑定。
    /// </summary>
    /// <param name="template">CSV 文件模板。</param>
    public static void ValidateDocumentTemplate(CsvDocumentTemplate template)
    {
        if (template == null) throw new ArgumentNullException(nameof(template));
        if (template.Version != 1) throw new CsvDocumentException("不支持的 CSV 文件模板版本。");
        if (template.SplitChar == null || template.SplitChar.Length != 1 || "\"\r\n\0".Contains(template.SplitChar[0]))
            throw new CsvDocumentException("分隔符必须是单个字符，且不能是引号、换行或空字符。");
        if (!ValidPath(template.TestKeyPath)) throw new CsvDocumentException("请提供有效的工位身份属性路径。");
        if (template.PreambleRows == null || template.Columns == null || template.Columns.Count == 0)
            throw new CsvDocumentException("模板必须包含至少一个数据列。");
        for (var r = 0; r < template.PreambleRows.Count; r++)
        {
            var row = template.PreambleRows[r];
            if (row == null) throw new CsvDocumentException("说明行不能为 null；空行请使用空集合。", preambleRowIndex: r);
            for (var c = 0; c < row.Count; c++)
                AtCell(() => ValidateBinding(row[c], true), null, r, c);
        }
        for (var c = 0; c < template.Columns.Count; c++)
        {
            var column = template.Columns[c];
            AtCell(() =>
            {
                if (column == null || string.IsNullOrWhiteSpace(column.Header)) throw new ArgumentException("请填写表头。");
                ValidateBinding(column.Value, false);
            }, c);
        }
    }

    /// <summary>
    /// 判断属性路径是否符合模板访问规则。
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    /// <returns>属性路径是否符合模板访问规则的判断结果。</returns>
    private static bool ValidPath(string? path) => !string.IsNullOrWhiteSpace(path)
        && path.Split('.').All(p => p.Length > 0 && (char.IsLetter(p[0]) || p[0] == '_')
            && p.All(ch => char.IsLetterOrDigit(ch) || ch == '_'));

    /// <summary>
    /// 检查模板单元格的来源类型、路径和格式。
    /// </summary>
    /// <param name="binding">数据或设备绑定。</param>
    /// <param name="preamble">是否位于文件说明区。</param>
    private static void ValidateBinding(CsvValueBinding? binding, bool preamble, bool allowParts = true)
    {
        if (binding == null || !Enum.IsDefined(typeof(CsvValueSource), binding.Source)) throw new ArgumentException("数据来源无效。");
        if (binding.Text == null || binding.Path == null || binding.TestKey == null || binding.CollectionPath == null
            || binding.ItemKeyPath == null || binding.ItemKey == null || binding.Format == null)
            throw new ArgumentException("绑定中的文本字段不能为 null；空内容请使用空字符串。");
        if (binding.Parts is { } parts)
        {
            if (!preamble || !allowParts || binding.Source != CsvValueSource.Literal || parts.Count == 0)
                throw new ArgumentException("仅说明行允许连接固定内容和文件公共字段。");
            foreach (var part in parts) ValidateBinding(part, true, allowParts: false);
            return;
        }
        if (preamble && binding.Source is CsvValueSource.Common or CsvValueSource.Test)
            throw new ArgumentException("说明行只能使用固定内容或文件公共信息。");
        if (binding.Source == CsvValueSource.Literal) return;
        if (!ValidPath(binding.Path)) throw new ArgumentException("请选择有效的数据字段。");
        if (binding.Source == CsvValueSource.Test && string.IsNullOrWhiteSpace(binding.TestKey))
            throw new ArgumentException("请选择工位。");
        if (!string.IsNullOrEmpty(binding.CollectionPath) && (!ValidPath(binding.CollectionPath)
            || !ValidPath(binding.ItemKeyPath) || string.IsNullOrWhiteSpace(binding.ItemKey)))
            throw new ArgumentException("集合路径、点位身份路径及点位身份必须有效。");
    }

    /// <summary>
    /// 为模板解析错误添加行列位置信息。
    /// </summary>
    /// <param name="action">流程动作。</param>
    /// <param name="column">当前列。</param>
    /// <param name="row">当前行。</param>
    /// <param name="cell">单元格索引。</param>
    private static void AtCell(Action action, int? column = null, int? row = null, int? cell = null)
    {
        try { action(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var location = column.HasValue ? $"第 {column + 1} 列" : $"说明行 {row + 1}，单元格 {cell + 1}";
            throw new CsvDocumentException(location + "：" + ex.Message, column, row, cell, ex);
        }
    }

    /// <summary>
    /// 按与导出相同的规则生成 CSV 文本预览。
    /// </summary>
    /// <param name="template">CSV 文件模板。</param>
    /// <param name="documentData">文件级公共数据。</param>
    /// <param name="records">测试记录集合。</param>
    /// <returns>使用模板解析器生成的完整 CSV 预览。</returns>
    public CsvDocumentPreview PreviewDocument(CsvDocumentTemplate template, object? documentData,
        IEnumerable<CsvAggregateRecord> records) => RenderDocument(template, documentData, records, CancellationToken.None);

    /// <summary>
    /// 解析说明区和数据列，生成完整 CSV 文档内容。
    /// </summary>
    /// <param name="template">CSV 文件模板。</param>
    /// <param name="documentData">文件级公共数据。</param>
    /// <param name="records">测试记录集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>使用模板解析器生成的完整 CSV 预览。</returns>
    private static CsvDocumentPreview RenderDocument(CsvDocumentTemplate template, object? documentData,
        IEnumerable<CsvAggregateRecord> records, CancellationToken cancellationToken)
    {
        if (records == null) throw new ArgumentNullException(nameof(records));
        ValidateDocumentTemplate(template);
        // Freeze the layout before enumerating user-provided data.
        template = CsvDocumentJson.Deserialize(CsvDocumentJson.Serialize(template));
        var rows = new List<IReadOnlyList<string>>();
        for (var r = 0; r < template.PreambleRows.Count; r++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = new string[template.PreambleRows[r].Count];
            for (var c = 0; c < values.Length; c++)
                AtCell(() => values[c] = ResolveDocumentValue(template.PreambleRows[r][c], documentData, null, null) ?? "", null, r, c);
            rows.Add(Array.AsReadOnly(values));
        }
        var headerIndex = rows.Count;
        rows.Add(Array.AsReadOnly(template.Columns.Select(c => c.Header).ToArray()));
        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (record == null) throw new CsvDocumentException("数据记录不能为 null。");
            var tests = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var test in record.TestResults)
            {
                if (test == null) continue;
                var key = DocumentKey(ReadDocumentPath(test, template.TestKeyPath));
                if (key.Length == 0) throw new CsvDocumentException($"第 {rows.Count - headerIndex} 条数据的工位身份为空。");
                if (!tests.TryAdd(key, test)) throw new CsvDocumentException($"第 {rows.Count - headerIndex} 条数据存在重复工位身份：{key}。");
            }
            var values = new string[template.Columns.Count];
            for (var c = 0; c < values.Length; c++)
                AtCell(() => values[c] = ResolveDocumentValue(template.Columns[c].Value, documentData, record.CommonData, tests) ?? "", c);
            rows.Add(Array.AsReadOnly(values));
        }
        var csv = new StringBuilder();
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            csv.Append(string.Join(template.SplitChar, row.Select(v => Escape(v, template.SplitChar[0])))).Append("\r\n");
        }
        return new CsvDocumentPreview(rows.AsReadOnly(), headerIndex, csv.ToString());
    }

    /// <summary>
    /// 根据单元格绑定选择固定值、文件值、公共值或工位结果。
    /// </summary>
    /// <param name="binding">数据或设备绑定。</param>
    /// <param name="documentData">文件级公共数据。</param>
    /// <param name="commonData">数据行的公共值。</param>
    /// <param name="tests">按工位键组织的测试结果。</param>
    /// <returns>按模板绑定及格式解析出的单元格文本。</returns>
    private static string? ResolveDocumentValue(CsvValueBinding binding, object? documentData, object? commonData,
        IReadOnlyDictionary<string, object>? tests)
    {
        if (binding.Parts is { } parts)
        {
            var text = new StringBuilder();
            foreach (var part in parts)
            {
                var resolved = ResolveDocumentValue(part, documentData, commonData, tests);
                if (resolved is null) return null;
                text.Append(resolved);
            }
            return text.ToString();
        }
        if (binding.Source == CsvValueSource.Literal) return binding.Text ?? "";
        object? source = binding.Source switch
        {
            CsvValueSource.Document => documentData,
            CsvValueSource.Common => commonData,
            CsvValueSource.Test => tests != null && tests.TryGetValue(DocumentKey(binding.TestKey), out var test) ? test : null,
            _ => throw new ArgumentException("数据来源无效。")
        };
        if (!string.IsNullOrEmpty(binding.CollectionPath))
        {
            var collection = ReadDocumentPath(source, binding.CollectionPath);
            source = null;
            if (collection != null)
            {
                if (collection is not IEnumerable items || collection is string) throw new ArgumentException("指定的属性不是集合。");
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in items)
                {
                    if (item == null) continue;
                    var key = DocumentKey(ReadDocumentPath(item, binding.ItemKeyPath));
                    if (key.Length == 0 || !keys.Add(key)) throw new ArgumentException("集合中存在空白或重复的点位身份。");
                    if (key == DocumentKey(binding.ItemKey)) source = item;
                }
            }
        }
        var value = ReadDocumentPath(source, binding.Path);
        if (value == null) return null;
        if (string.IsNullOrEmpty(binding.Format)) return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (value is not IFormattable formattable) throw new ArgumentException("该数据类型不支持格式设置。");
        return formattable.ToString(binding.Format, CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>
    /// 从对象或公共来源快照中读取指定属性路径。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="path">属性访问路径。</param>
    /// <returns>对象或快照字典中的属性值。</returns>
    private static object? ReadDocumentPath(object? source, string path)
    {
        foreach (var part in path.Split('.'))
        {
            if (source == null) return null;
            if (source is IReadOnlyDictionary<string, object?> values)
            {
                if (!values.TryGetValue(part, out source)) throw new ArgumentException($"不存在公共属性路径 {path}（{part}）。");
                continue;
            }
            var type = source.GetType();
            var property = type.GetProperty(part, BindingFlags.Public | BindingFlags.Instance);
            if (property?.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                throw new ArgumentException($"类型 {type.Name} 不存在可读取的属性路径 {path}（{part}）。");
            source = property.GetValue(source);
        }
        return source;
    }

    /// <summary>
    /// 读取测试对象的稳定匹配键。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>测试对象用于工位匹配的稳定键。</returns>
    private static string DocumentKey(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return Guid.TryParse(text, out var guid) ? guid.ToString("D") : text;
    }

    /// <summary>
    /// 按文件模板生成完整 CSV 内容并原子替换目标文件。
    /// </summary>
    /// <param name="filePath">文件完整路径。</param>
    /// <param name="template">CSV 文件模板。</param>
    /// <param name="documentData">文件级公共数据。</param>
    /// <param name="records">测试记录集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task ExportDocumentAsync(string filePath, CsvDocumentTemplate template, object? documentData,
        IEnumerable<CsvAggregateRecord> records, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var preview = RenderDocument(template, documentData, records, cancellationToken);
        var fullPath = Path.GetFullPath(filePath);
        var fileLock = FileLocks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));
        await fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(temporary, preview.CsvText, new UTF8Encoding(true), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, fullPath, true);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            finally { fileLock.Release(); }
        }
    }
}
