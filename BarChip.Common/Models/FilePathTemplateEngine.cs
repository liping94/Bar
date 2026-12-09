using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BarChip.Common.Models.Csv;

namespace BarChip.Common.Models;

/// <summary>可本地化的路径校验消息。</summary>
public sealed record PathValidationMessage(string MessageKey, params object[] Args);

/// <summary>单层模板拆解出的片段（静态文本或 {{key:format}} 占位符）。</summary>
public sealed record PathSegmentPart(
    bool IsToken,
    string Text,
    string Key,
    string Format,
    string Raw,
    int Start,
    int Length);

/// <summary>单层模板语法解析结果。</summary>
public sealed record ParsedPathSegment(
    IReadOnlyList<PathSegmentPart> Parts,
    IReadOnlyList<PathValidationMessage> Errors);

/// <summary>单层模板的校验结果。</summary>
public sealed record PathSegmentValidationResult(
    ParsedPathSegment Parsed,
    IReadOnlyList<PathValidationMessage> Errors,
    IReadOnlyList<PathValidationMessage> Warnings);

/// <summary>运行时解析出的局部片段，标记是否经历过空值或非法字符替换。</summary>
public sealed record ResolvedPathFragment(
    string Text,
    bool IsSubstituted,
    string? OriginalValue,
    string? ReasonKey,
    params object[] ReasonArgs);

/// <summary>单层模板解析结果。</summary>
public sealed record ResolvedPathSegment(
    string Text,
    string RawCombined,
    IReadOnlyList<ResolvedPathFragment> Fragments);

/// <summary>完整路径实时预览结果。</summary>
public sealed record ResolvedPathPreview(
    string RootPath,
    IReadOnlyList<ResolvedPathSegment> Folders,
    ResolvedPathSegment FileName,
    string Extension,
    string FullPath,
    bool ExceedsLegacyMaxPath);

/// <summary>路径模板字段目录：从 CsvFileInfo / CsvChipInfo 自动发现并补充工位、测点与扫描字段。</summary>
public static class FilePathFieldCatalog
{
    public const string BarGroupKey = "PathFieldGroupBar";
    public const string TimeGroupKey = "PathFieldGroupTime";
    public const string StationGroupKey = "PathFieldGroupStation";
    public const string ChipGroupKey = "PathFieldGroupChip";
    public const string PointGroupKey = "PathFieldGroupPoint";

    public static IReadOnlyList<string> DateFormats { get; } =
    [
        "yyyyMMdd",
        "yyyy-MM-dd",
        "yyyyMM",
        "yyyy",
        "MM",
        "dd",
        "HHmmss",
        "yyyyMMdd_HHmmss"
    ];

    public static IReadOnlyList<string> IntegerFormats { get; } =
    [
        "",
        "D2",
        "D3",
        "D4"
    ];

    public static IReadOnlyList<FilePathFieldDefinition> All { get; } = BuildAll();

    private static readonly IReadOnlyDictionary<string, FilePathFieldDefinition> ByKey =
        All.ToDictionary(field => field.Key, StringComparer.Ordinal);

    public static FilePathFieldDefinition? Find(string? key)
        => !string.IsNullOrWhiteSpace(key) && ByKey.TryGetValue(key.Trim(), out var field) ? field : null;

    public static bool Contains(string? key) => Find(key) is not null;

    private static IReadOnlyList<FilePathFieldDefinition> BuildAll()
    {
        var list = new List<FilePathFieldDefinition>();

        // 1. Bar 公共信息与时间字段：复用 CsvFileInfo 上的 [DataField] 声明。
        foreach (var prop in typeof(CsvFileInfo).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = prop.GetCustomAttribute<DataFieldAttribute>();
            if (attr is null) continue;
            var underlying = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            var isDate = underlying == typeof(DateTimeOffset) || underlying == typeof(DateTime);
            list.Add(new FilePathFieldDefinition(
                Key: "common|" + attr.Id,
                DisplayNameKey: attr.DisplayName,
                GroupKey: isDate ? TimeGroupKey : BarGroupKey,
                ValueKind: isDate ? FilePathFieldValueKind.DateTime : FilePathFieldValueKind.String,
                DefaultFormat: isDate ? "yyyyMMdd" : ""));
        }

        // 2. 工位字段。
        list.Add(new FilePathFieldDefinition("station|Name", "PathFieldStationName", StationGroupKey, FilePathFieldValueKind.String));
        list.Add(new FilePathFieldDefinition("station|Prefix", "PathFieldStationPrefix", StationGroupKey, FilePathFieldValueKind.String));

        // 3. Chip 级字段：复用 CsvChipInfo 上的 [DataField] 声明。
        foreach (var prop in typeof(CsvChipInfo).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = prop.GetCustomAttribute<DataFieldAttribute>();
            if (attr is null) continue;
            list.Add(new FilePathFieldDefinition(
                Key: "chip|" + attr.Id,
                DisplayNameKey: attr.DisplayName,
                GroupKey: ChipGroupKey,
                ValueKind: FilePathFieldValueKind.Integer));
        }

        // 4. 逐点与扫描索引字段。
        list.Add(new FilePathFieldDefinition("point|Index", "PathFieldPointIndex", PointGroupKey, FilePathFieldValueKind.Integer));
        list.Add(new FilePathFieldDefinition("point|Order", "PathFieldPointOrder", PointGroupKey, FilePathFieldValueKind.Integer));
        list.Add(new FilePathFieldDefinition("point|Name", "PathFieldPointName", PointGroupKey, FilePathFieldValueKind.String));
        list.Add(new FilePathFieldDefinition("run|ScanNumber", "PathFieldScanNumber", PointGroupKey, FilePathFieldValueKind.Integer));
        list.Add(new FilePathFieldDefinition("run|ActionIndex", "PathFieldActionIndex", PointGroupKey, FilePathFieldValueKind.Integer));

        return list;
    }
}

/// <summary>文件路径模板的解析、校验与运行时路径生成引擎（无 UI 依赖）。</summary>
public static class FilePathTemplateEngine
{
    public const int LegacyMaxPathLength = 260;
    public const int MaxKeyLength = 64;

    private static readonly char[] IllegalPathChars = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];
    private static readonly Regex ReservedNameRegex = new("^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ValidKeyRegex = new("^[A-Za-z0-9._-]+$", RegexOptions.Compiled);

    /// <summary>校验路径条目的唯一 Key。</summary>
    public static PathValidationMessage? ValidateKey(string? key, IEnumerable<string>? existingKeys = null)
    {
        var trimmed = key?.Trim() ?? "";
        if (trimmed.Length == 0)
            return new PathValidationMessage("PathTplErrKeyRequired");
        if (trimmed.Length > MaxKeyLength || !ValidKeyRegex.IsMatch(trimmed))
            return new PathValidationMessage("PathTplErrKeyInvalid");
        if (existingKeys is not null && existingKeys.Any(other => string.Equals(other?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
            return new PathValidationMessage("PathTplErrKeyDuplicate");
        return null;
    }

    /// <summary>解析单层模板字符串中的文本和 {{key:format}} 占位符。</summary>
    public static ParsedPathSegment ParseSegment(string? template)
    {
        var parts = new List<PathSegmentPart>();
        var errors = new List<PathValidationMessage>();
        var src = template ?? "";
        var index = 0;

        while (index < src.Length)
        {
            var open = src.IndexOf("{{", index, StringComparison.Ordinal);
            if (open < 0)
            {
                parts.Add(new PathSegmentPart(false, src[index..], "", "", src[index..], index, src.Length - index));
                break;
            }
            if (open > index)
            {
                var text = src[index..open];
                parts.Add(new PathSegmentPart(false, text, "", "", text, index, open - index));
            }
            var close = src.IndexOf("}}", open + 2, StringComparison.Ordinal);
            if (close < 0)
            {
                errors.Add(new PathValidationMessage("PathTplErrTokenUnclosed"));
                var tail = src[open..];
                parts.Add(new PathSegmentPart(false, tail, "", "", tail, open, src.Length - open));
                break;
            }
            var inner = src[(open + 2)..close];
            var raw = src[open..(close + 2)];
            if (string.IsNullOrWhiteSpace(inner))
            {
                errors.Add(new PathValidationMessage("PathTplErrTokenEmpty"));
            }
            else if (inner.Contains("{{", StringComparison.Ordinal))
            {
                errors.Add(new PathValidationMessage("PathTplErrTokenNested"));
            }
            else
            {
                var colon = inner.IndexOf(':');
                var key = (colon < 0 ? inner : inner[..colon]).Trim();
                var format = colon < 0 ? "" : inner[(colon + 1)..];
                if (key.Length == 0)
                {
                    errors.Add(new PathValidationMessage("PathTplErrTokenMissingKey"));
                }
                else
                {
                    if (!FilePathFieldCatalog.Contains(key))
                        errors.Add(new PathValidationMessage("PathTplErrUnknownField0", key));
                    parts.Add(new PathSegmentPart(true, "", key, format, raw, open, close + 2 - open));
                }
            }
            index = close + 2;
        }

        return new ParsedPathSegment(parts, errors);
    }

    /// <summary>校验单层路径模板（语法、静态文本非法字符、系统保留名及末尾空白/点号警告）。</summary>
    public static PathSegmentValidationResult ValidateSegment(
        string? template,
        IReadOnlyDictionary<string, object?>? sampleValues,
        FilePathTemplate settings)
    {
        var errors = new List<PathValidationMessage>();
        var warnings = new List<PathValidationMessage>();

        if (string.IsNullOrWhiteSpace(template))
        {
            errors.Add(new PathValidationMessage("PathTplErrSegmentEmpty"));
            return new PathSegmentValidationResult(ParseSegment(""), errors, warnings);
        }

        var parsed = ParseSegment(template);
        errors.AddRange(parsed.Errors);

        foreach (var part in parsed.Parts)
        {
            if (!part.IsToken && ContainsIllegalPathChar(part.Text))
            {
                errors.Add(new PathValidationMessage("PathTplErrIllegalTextChars"));
                break;
            }
        }

        var resolved = ResolveSegment(parsed, sampleValues, settings);
        if (ReservedNameRegex.IsMatch(resolved.Text))
            errors.Add(new PathValidationMessage("PathTplErrReservedName0", resolved.Text));

        if (resolved.RawCombined.Length > 0 && (resolved.RawCombined[^1] == ' ' || resolved.RawCombined[^1] == '.'))
            warnings.Add(new PathValidationMessage("PathTplWarnTrailingSpaceDot"));

        return new PathSegmentValidationResult(parsed, errors, warnings);
    }

    /// <summary>校验自定义文件扩展名（允许为空；非空时须以 '.' 开头且无非法字符或尾部 '.'）。</summary>
    public static PathValidationMessage? ValidateExtension(string? extension)
    {
        if (string.IsNullOrEmpty(extension))
            return null;
        if (!extension.StartsWith('.'))
            return new PathValidationMessage("PathTplErrExtDotPrefix");
        if (extension == ".")
            return new PathValidationMessage("PathTplErrExtEmptyBody");
        if (extension.Any(char.IsWhiteSpace))
            return new PathValidationMessage("PathTplErrExtWhitespace");
        if (ContainsIllegalPathChar(extension))
            return new PathValidationMessage("PathTplErrExtIllegalChars");
        if (extension.EndsWith('.'))
            return new PathValidationMessage("PathTplErrExtTrailingDot");
        return null;
    }

    /// <summary>校验空值替代与非法字符替换设置。</summary>
    public static (PathValidationMessage? EmptyValueError, PathValidationMessage? ReplacementError) ValidateOutputRules(
        string? emptyValue,
        string? invalidCharReplacement)
    {
        PathValidationMessage? emptyErr = null;
        if (string.IsNullOrWhiteSpace(emptyValue))
            emptyErr = new PathValidationMessage("PathTplErrEmptyValueRequired");
        else if (ContainsIllegalPathChar(emptyValue))
            emptyErr = new PathValidationMessage("PathTplErrEmptyValueIllegal");

        PathValidationMessage? repErr = null;
        if (string.IsNullOrEmpty(invalidCharReplacement) || invalidCharReplacement.Length != 1)
            repErr = new PathValidationMessage("PathTplErrReplaceSingleChar");
        else if (ContainsIllegalPathChar(invalidCharReplacement))
            repErr = new PathValidationMessage("PathTplErrReplaceIllegal");

        return (emptyErr, repErr);
    }

    /// <summary>校验整份模板定义是否可用于保存和导出。</summary>
    public static IReadOnlyList<PathValidationMessage> ValidateTemplate(
        FilePathTemplate template,
        IReadOnlyDictionary<string, object?>? sampleValues = null)
    {
        var errors = new List<PathValidationMessage>();
        var normalized = (template ?? new FilePathTemplate()).Normalize();

        foreach (var folder in normalized.Folders)
            errors.AddRange(ValidateSegment(folder, sampleValues, normalized).Errors);

        errors.AddRange(ValidateSegment(normalized.FileName, sampleValues, normalized).Errors);

        if (ValidateExtension(normalized.Extension) is { } extErr)
            errors.Add(extErr);

        var (emptyErr, repErr) = ValidateOutputRules(normalized.EmptyValue, normalized.InvalidCharReplacement);
        if (emptyErr is not null) errors.Add(emptyErr);
        if (repErr is not null) errors.Add(repErr);

        return errors;
    }

    /// <summary>归一化并校验数据存储设置中的所有路径条目。</summary>
    public static IReadOnlyList<FilePathEntry> NormalizeAndValidateEntries(IReadOnlyList<FilePathEntry>? entries)
    {
        if (entries is null || entries.Count == 0)
            return Array.Empty<FilePathEntry>();

        var result = new List<FilePathEntry>(entries.Count);
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in entries)
        {
            if (raw is null)
                throw new InvalidDataException("自定义文件路径列表中包含空条目。");
            var entry = raw.Normalize();
            if (ValidateKey(entry.Key, seenKeys) is { } keyError)
                throw new InvalidDataException($"自定义文件路径 Key“{entry.Key}”无效（{keyError.MessageKey}）。");
            seenKeys.Add(entry.Key);

            var templateErrors = ValidateTemplate(entry.Template);
            if (templateErrors.Count > 0)
                throw new InvalidDataException($"自定义文件路径“{entry.Key}”模板无效（{templateErrors[0].MessageKey}）。");

            result.Add(entry);
        }

        return result;
    }

    /// <summary>仅校验路径条目列表是否有效。</summary>
    public static bool ValidateEntries(IReadOnlyList<FilePathEntry>? entries)
    {
        try
        {
            _ = NormalizeAndValidateEntries(entries);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>将单层模板解析为实际路径片段，并对占位符中的空值和非法字符进行安全替换。</summary>
    public static ResolvedPathSegment ResolveSegment(
        ParsedPathSegment parsed,
        IReadOnlyDictionary<string, object?>? values,
        FilePathTemplate settings)
    {
        var emptySub = string.IsNullOrWhiteSpace(settings.EmptyValue) ? "Unknown" : settings.EmptyValue.Trim();
        var charSub = !string.IsNullOrEmpty(settings.InvalidCharReplacement) && !ContainsIllegalPathChar(settings.InvalidCharReplacement)
            ? settings.InvalidCharReplacement[0]
            : '_';

        var fragments = new List<ResolvedPathFragment>(parsed.Parts.Count);
        var combined = new StringBuilder();

        foreach (var part in parsed.Parts)
        {
            if (!part.IsToken)
            {
                fragments.Add(new ResolvedPathFragment(part.Text, false, null, null));
                combined.Append(part.Text);
                continue;
            }

            object? rawObj = null;
            values?.TryGetValue(part.Key, out rawObj);

            var fieldMeta = FilePathFieldCatalog.Find(part.Key);
            var formatted = FormatFieldValue(rawObj, fieldMeta, part.Format);

            if (string.IsNullOrWhiteSpace(formatted))
            {
                fragments.Add(new ResolvedPathFragment(emptySub, true, "", "PathTplReasonEmpty0", emptySub));
                combined.Append(emptySub);
            }
            else if (ContainsIllegalPathChar(formatted))
            {
                var sanitized = SanitizePathValue(formatted, charSub);
                fragments.Add(new ResolvedPathFragment(sanitized, true, formatted, "PathTplReasonIllegal2", formatted, sanitized));
                combined.Append(sanitized);
            }
            else
            {
                fragments.Add(new ResolvedPathFragment(formatted, false, null, null));
                combined.Append(formatted);
            }
        }

        var rawCombined = combined.ToString();
        var text = rawCombined.TrimEnd(' ', '.');
        if (text.Length == 0 && rawCombined.Length > 0)
            text = emptySub;

        return new ResolvedPathSegment(text, rawCombined, fragments);
    }

    /// <summary>生成完整路径预览结构。</summary>
    public static ResolvedPathPreview ResolvePreview(
        string rootPath,
        FilePathTemplate template,
        IReadOnlyDictionary<string, object?>? values)
    {
        var normalized = (template ?? new FilePathTemplate()).Normalize();
        var folderResults = normalized.Folders
            .Select(tpl => ResolveSegment(ParseSegment(tpl), values, normalized))
            .ToArray();
        var fileResult = ResolveSegment(ParseSegment(normalized.FileName), values, normalized);

        var folders = folderResults
            .Select(r => string.IsNullOrEmpty(r.Text) ? (string.IsNullOrWhiteSpace(normalized.EmptyValue) ? "Unknown" : normalized.EmptyValue) : r.Text)
            .ToArray();
        var fileBase = string.IsNullOrEmpty(fileResult.Text) ? (string.IsNullOrWhiteSpace(normalized.EmptyValue) ? "Unknown" : normalized.EmptyValue) : fileResult.Text;
        var fullPath = JoinWindowsPath(rootPath, folders, fileBase + normalized.Extension);

        return new ResolvedPathPreview(
            rootPath,
            folderResults,
            fileResult,
            normalized.Extension,
            fullPath,
            fullPath.Length > LegacyMaxPathLength);
    }

    /// <summary>从 DataStorageSettings 按 Key 解析实际落盘路径，支持冲突策略与自动建目录。</summary>
    public static string ResolvePath(
        DataStorageSettings storage,
        string key,
        IReadOnlyDictionary<string, object?>? values,
        bool applyConflictPolicy = true,
        bool ensureDirectory = false,
        Func<string, bool>? fileExists = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        var entry = storage.GetPathTemplate(key);
        var template = entry.Template.Normalize();

        var rootPath = template.RootSource == FilePathRootSource.Server
            ? (storage.ServerEnabled && !string.IsNullOrWhiteSpace(storage.ServerPath)
                ? storage.ServerPath
                : throw new InvalidOperationException($"自定义路径“{entry.Key}”配置为输出到服务器目录，但系统尚未启用或配置服务器路径。"))
            : storage.LocalPath;

        if (string.IsNullOrWhiteSpace(rootPath))
            throw new InvalidOperationException($"自定义路径“{entry.Key}”的根目录为空。");

        var preview = ResolvePreview(rootPath, template, values);
        var resolvedPath = preview.FullPath;

        if (applyConflictPolicy && template.Conflict != FilePathConflictPolicy.Overwrite)
        {
            var exists = fileExists ?? File.Exists;
            resolvedPath = ApplyConflictPolicy(preview, template, values, exists);
        }

        if (ensureDirectory)
        {
            var dir = Path.GetDirectoryName(resolvedPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }

        return resolvedPath;
    }

    private static string ApplyConflictPolicy(
        ResolvedPathPreview preview,
        FilePathTemplate template,
        IReadOnlyDictionary<string, object?>? values,
        Func<string, bool> exists)
    {
        var candidate = preview.FullPath;
        if (!exists(candidate) && template.Conflict == FilePathConflictPolicy.Sequence)
            return candidate;

        var dir = Path.GetDirectoryName(candidate) ?? "";
        var fileBase = preview.FileName.Text;
        var ext = preview.Extension;

        if (template.Conflict == FilePathConflictPolicy.Timestamp)
        {
            if (!exists(candidate))
                return candidate;

            var exportTime = DateTimeOffset.Now;
            if (values is not null && values.TryGetValue("common|ExportTime", out var rawTime) && TryAsDateTimeOffset(rawTime, out var parsedTime))
                exportTime = parsedTime;

            var stamp = exportTime.ToString("HHmmss", CultureInfo.InvariantCulture);
            var stampedBase = $"{fileBase}_{stamp}";
            var stampedCandidate = Path.Combine(dir, stampedBase + ext);
            if (!exists(stampedCandidate))
                return stampedCandidate;

            return FindNextSequentialPath(dir, stampedBase, ext, exists);
        }

        return FindNextSequentialPath(dir, fileBase, ext, exists);
    }

    private static string FindNextSequentialPath(string dir, string baseName, string ext, Func<string, bool> exists)
    {
        for (var i = 1; i < int.MaxValue; i++)
        {
            var next = Path.Combine(dir, $"{baseName}_{i}{ext}");
            if (!exists(next))
                return next;
        }
        return Path.Combine(dir, $"{baseName}_{Guid.NewGuid():N}{ext}");
    }

    private static string FormatFieldValue(object? rawObj, FilePathFieldDefinition? meta, string format)
    {
        if (rawObj is null) return "";

        if (meta?.ValueKind == FilePathFieldValueKind.DateTime || rawObj is DateTimeOffset or DateTime)
        {
            if (TryAsDateTimeOffset(rawObj, out var dto))
            {
                var pattern = !string.IsNullOrEmpty(format)
                    ? format
                    : (meta is not null && !string.IsNullOrEmpty(meta.DefaultFormat) ? meta.DefaultFormat : "yyyyMMdd");
                try
                {
                    return dto.ToString(pattern, CultureInfo.InvariantCulture);
                }
                catch (FormatException)
                {
                    return dto.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                }
            }
            return "";
        }

        if (!string.IsNullOrEmpty(format) && rawObj is IFormattable formattable)
        {
            try
            {
                return formattable.ToString(format, CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                return Convert.ToString(rawObj, CultureInfo.InvariantCulture) ?? "";
            }
        }

        return Convert.ToString(rawObj, CultureInfo.InvariantCulture) ?? "";
    }

    private static bool TryAsDateTimeOffset(object? value, out DateTimeOffset result)
    {
        switch (value)
        {
            case DateTimeOffset dto:
                result = dto;
                return true;
            case DateTime dt:
                result = new DateTimeOffset(dt);
                return true;
            case string s when !string.IsNullOrWhiteSpace(s) && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed):
                result = parsed;
                return true;
            default:
                result = default;
                return false;
        }
    }

    public static string JoinWindowsPath(string rootPath, IEnumerable<string> folders, string fileNameWithExt)
    {
        var cleanRoot = (rootPath ?? "").TrimEnd('\\', '/');
        var segments = new List<string>();
        if (cleanRoot.Length > 0)
            segments.Add(cleanRoot);
        foreach (var folder in folders)
        {
            if (!string.IsNullOrWhiteSpace(folder))
                segments.Add(folder);
        }
        segments.Add(fileNameWithExt);
        return string.Join('\\', segments);
    }

    public static bool ContainsIllegalPathChar(string? text)
        => !string.IsNullOrEmpty(text) && text.IndexOfAny(IllegalPathChars) >= 0;

    private static string SanitizePathValue(string value, char replacement)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(IllegalPathChars, chars[i]) >= 0)
                chars[i] = replacement;
        }
        return new string(chars);
    }
}
