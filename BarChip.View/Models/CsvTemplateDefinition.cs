using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.View.Services.Csv;
using FileOperation.Csv;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.View.Models;

/// <summary>工作台直接保存用户排好的列和文件开头，每列绑定一个稳定字段。</summary>
public sealed class CsvTemplateDefinition
{
    public const string CurrentKind = "bar-csv-resultitem-template";
    public const int CurrentVersion = 8;
    private const string Scalar = "scalar";
    private const string ConditionPrefix = "condition|";
    private const string PublicPrefix = "common|";
    private static readonly Regex TokenPattern = new(@"\{\{([^{}]*)\}\}", RegexOptions.Compiled);
    private static readonly IReadOnlyDictionary<string, string> PublicAliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [PublicPrefix + "BarId"] = "bar.number",
        [PublicPrefix + "Batch"] = "bar.batch",
        [PublicPrefix + "Tester"] = "bar.operator",
        [PublicPrefix + "TestStartTime"] = "bar.time",
        [PublicPrefix + "ModelName"] = "bar.model",
        [PublicPrefix + "ChipNumber"] = "chip.number",
        [PublicPrefix + "SlotNumber"] = "chip.slot"
    };
    private static readonly IReadOnlyDictionary<string, string> TokenFieldKeys =
        PublicAliases.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    [JsonProperty("kind")] public string Kind { get; set; } = CurrentKind;
    [JsonProperty("version")] public int Version { get; set; } = CurrentVersion;
    [JsonProperty("name")] public string Name { get; set; } = Text("UiMultiStationTestReport");
    [JsonProperty("columns")] public List<CsvTemplateColumn> Columns { get; set; } = [];
    [JsonProperty("preamble")] public List<CsvTemplatePreambleRow> Preamble { get; set; } = [];
    [JsonProperty("includePreamble")] public bool IncludePreamble { get; set; }
    [JsonProperty("delimiter")] public string Delimiter { get; set; } = ",";
    [JsonProperty("stationSnapshots")] public List<CsvStationSnapshot> StationSnapshots { get; set; } = [];

    public static readonly string[] HeaderOrders =
    [
        "prefix name condition", "prefix condition name",
        "name prefix condition", "name condition prefix",
        "condition prefix name", "condition name prefix"
    ];

    private static readonly IReadOnlyList<ResultFieldDefinition> ResultFields = ResultMetadata.Fields(typeof(ResultItem));

    /// <summary>新模板提供少量可直接预览的列，后续字段由用户逐个加入。</summary>
    public static CsvTemplateDefinition Create(CsvTemplateCatalog catalog)
    {
        var definition = new CsvTemplateDefinition();
        definition.CaptureSources(catalog);
        var fields = definition.GetFields();
        var wavelengthGroups = fields.Where(item => item.Kind == CsvTemplateFieldKind.Result
            && item.Binding.Path == nameof(OsaPoint.CenterWavelength)).GroupBy(item => item.StationId).ToArray();
        // 示例如原型一样，优先展示不同工位的光谱列。
        var wavelengths = wavelengthGroups.Length > 1
            ? wavelengthGroups[0].Take(2).Concat(wavelengthGroups[1].Take(1))
            : wavelengthGroups.SelectMany(group => group.Take(3));
        var livIthFields = fields.Where(item => item.Kind == CsvTemplateFieldKind.Result
            && item.Binding.CollectionPath == $"Result.{nameof(ResultItem.LivResults)}"
            && item.Binding.Path == nameof(LivScanResult.Ith)).ToArray();
        var initialColumns = fields.Where(item => item.Key == PublicPrefix + "ChipNumber")
            .Concat(livIthFields.Length == 1 ? livIthFields : [])
            .Concat(wavelengths)
            .Concat(fields.Where(item => item.Kind == CsvTemplateFieldKind.Result && item.Binding.Path == "Result.Passed").TakeLast(1));
        definition.Columns.AddRange(initialColumns.Select(definition.CreateBoundColumn));

        var preambleKeys = new[] { "BarId", "Batch", "TestStartTime" }.Select(key => PublicPrefix + key)
            .Concat(fields.Where(field => field.Kind == CsvTemplateFieldKind.Condition
                && field.Key.EndsWith("|TemperatureCondition.TargetTemperature", StringComparison.Ordinal)).Take(1).Select(field => field.Key));
        var index = fields.ToDictionary(field => field.Key, StringComparer.Ordinal);
        foreach (var key in preambleKeys)
        {
            var field = index[key];
            definition.Preamble.Add(new()
            {
                Label = field.Label,
                Value = BindingExpression(key) + (field.Unit.Length == 0 ? "" : " " + field.Unit)
            });
        }
        return definition;
    }

    /// <summary>保存或运行时刷新工位前缀和条件，列的字段键及顺序由编辑器决定。</summary>
    public void CaptureSources(CsvTemplateCatalog catalog) => CaptureSources(catalog.Stations);

    public void CaptureSources(IReadOnlyList<CsvTemplateStation> stations)
    {
        StationSnapshots = stations.Select(station => new CsvStationSnapshot
        {
            StationId = station.Key,
            Name = station.Label,
            Code = station.Prefix,
            Points = station.Groups.Select(group => new CsvPointSnapshot
            {
                SourceId = group.SourceId, PointId = group.Key, Name = group.Label, ConditionLabel = group.ConditionLabel
            }).ToList(),
            Conditions = station.Conditions.Select(condition => condition with
            {
                Value = station.Participates && condition.Value is { Type: not JTokenType.Null } value
                    ? (JValue)value.DeepClone() : null
            }).ToList()
        }).ToList();
    }

    /// <summary>字段目录由文件信息、Chip 信息、当前工位配置及结果元数据组成。</summary>
    public IReadOnlyList<CsvTemplateFieldDescriptor> GetFields()
    {
        var fields = new List<CsvTemplateFieldDescriptor>();
        foreach (var item in CsvPublicFieldCatalog.Fields)
        {
            var kind = item.PerChip ? CsvTemplateFieldKind.Chip : CsvTemplateFieldKind.Document;
            var label = item.PerChip ? Text("CsvFieldsChip") : Text("CsvFieldsFile");
            var numeric = ResultMetadata.IsNumber(Nullable.GetUnderlyingType(item.Property.PropertyType) ?? item.Property.PropertyType);
            fields.Add(new(PublicPrefix + item.Id, item.Label, item.PerChip ? "chip" : "bar", label,
                item.Path, item.Unit, kind, numeric, item.DefaultHeader, numeric ? 0 : null, item.Binding));
        }

        foreach (var station in StationSnapshots)
        {
            foreach (var condition in station.Conditions)
            {
                var point = station.Points.FirstOrDefault(point => condition.Key.StartsWith(point.Key + "|", StringComparison.Ordinal));
                var pointCondition = point?.ConditionLabel ?? "";
                fields.Add(new(ConditionPrefix + station.StationId + "|" + condition.Key, condition.Label, station.StationId, station.Name,
                    condition.SourceLabel, condition.Unit, CsvTemplateFieldKind.Condition, condition.DefaultDecimals.HasValue,
                    WithUnit(condition.DefaultHeader ?? condition.Label, condition.Unit), condition.DefaultDecimals, new(),
                    station.StationId, station.Code, pointCondition, condition.Value) { CatalogPoint = point });
            }

            foreach (var result in ResultFields.Where(result => result.Collection is null))
                fields.Add(DescribeResult(station, result));

            foreach (var points in station.Points.GroupBy(point => point.SourceId, StringComparer.Ordinal))
            {
                var metrics = ResultFields.Where(field => field.Collection?.SourceId == points.Key).ToArray();
                foreach (var (point, index) in points.Select((point, index) => (point, index)))
                    foreach (var metric in metrics)
                        fields.Add(DescribeResult(station, metric, point, index));
            }
        }
        return fields;
    }

    private static CsvTemplateFieldDescriptor DescribeResult(CsvStationSnapshot station, ResultFieldDefinition member,
        CsvPointSnapshot? point = null, int index = 0)
    {
        var numeric = ResultMetadata.IsNumber(member.ValueType);
        var binding = new CsvValueBinding
        {
            Source = CsvValueSource.Test,
            TestKey = station.StationId,
            Path = point is null ? "Result." + member.MemberPath : member.MemberPath,
            CollectionPath = member.Collection is { } collection ? "Result." + collection.PropertyPath : "",
            ItemKey = point?.PointId ?? "",
            Format = member.ValueType == typeof(DateTime) || member.ValueType == typeof(DateTimeOffset)
                ? "yyyy-MM-dd HH:mm:ss" : ""
        };
        var display = LangService.Instance.TranslateDisplay(member.DisplayName);
        var detail = point is null ? binding.Path : $"{binding.CollectionPath}[{point.PointId}].{binding.Path}";
        var name = Text(member.DefaultHeader);
        var header = point is null ? name : name + index.ToString(CultureInfo.InvariantCulture);
        return new(Key(station.StationId, point?.Key, member.Key), point is null ? display : $"{point.Name} · {display}",
            station.StationId, station.Name, detail, member.Unit, CsvTemplateFieldKind.Result, numeric,
            header, numeric ? 3 : null, binding, station.StationId, station.Code, point?.ConditionLabel ?? "")
        {
            CatalogPoint = point
        };
    }

    private static string WithUnit(string label, string unit) => unit.Length == 0 ? label : $"{label} ({unit})";

    public static string Key(string station, string? point, string metric) => $"{station}|{point ?? Scalar}|{metric}";

    public CsvTemplateColumn CreateColumn(string? fieldKey = null) =>
        CreateBoundColumn(fieldKey is null ? null : GetFields().FirstOrDefault(field => field.Key == fieldKey));

    private CsvTemplateColumn CreateBoundColumn(CsvTemplateFieldDescriptor? field) => new()
    {
        FieldKey = field?.Key,
        Header = field?.DefaultHeader ?? Text("CsvWorkbenchNewColumn"),
        IncludeStationPrefix = field?.CanUseStationPrefix == true,
        IncludePointCondition = field?.CanUseCondition == true,
        Decimals = field?.DefaultDecimals
    };

    public string PreviewHeader(CsvTemplateColumn column) =>
        PreviewHeader(column, GetFields().FirstOrDefault(field => field.Key == column.FieldKey));

    public string PreviewHeader(CsvTemplateColumn column, CsvTemplateFieldDescriptor? source) =>
        BuildHeader(column, source, normalize: false);

    private static string BuildHeader(CsvTemplateColumn column, CsvTemplateFieldDescriptor? source, bool normalize)
    {
        var order = HeaderOrders.Contains(column.HeaderOrder) ? column.HeaderOrder : HeaderOrders[0];
        var joiner = ValidJoiner(column.HeaderJoiner) ? column.HeaderJoiner : "";
        var baseName = normalize && !ValidHeader(column.Header) ? Text("CsvWorkbenchNewColumn") : column.Header;
        var values = order.Split(' ').Select(part => part switch
        {
            "prefix" when column.IncludeStationPrefix => source?.StationPrefix ?? "",
            "condition" when column.IncludePointCondition => source?.ConditionLabel ?? "",
            "name" => baseName,
            _ => ""
        });
        return string.Join(joiner, values.Where(value => !string.IsNullOrEmpty(value)));
    }

    public static string BindingExpression(string? fieldKey) =>
        fieldKey is null ? "" : "{{" + PublicAliases.GetValueOrDefault(fieldKey, fieldKey) + "}}";

    public JObject Json() => JObject.FromObject(this);

    public static bool IsCurrent(JObject? json) => json?["kind"]?.Type == JTokenType.String
        && json.Value<string>("kind") == CurrentKind
        && json["version"] is JValue { Type: JTokenType.Integer } version && JToken.DeepEquals(version, new JValue(CurrentVersion));

    public static CsvTemplateDefinition Parse(JObject json)
    {
        Require(IsCurrent(json), "CsvCurrentTemplateRequired");
        var value = json.ToObject<CsvTemplateDefinition>(JsonSerializer.Create(new()
        {
            TypeNameHandling = TypeNameHandling.None,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            MissingMemberHandling = MissingMemberHandling.Error,
            MaxDepth = 32
        })) ?? throw new InvalidDataException(Text("UiTemplateIsEmpty"));
        value.Validate();
        return value;
    }

    /// <summary>校验可序列化结构。表头、占位符等编辑错误在对应字段显示。</summary>
    public void Validate()
    {
        Require(Kind == CurrentKind && Version == CurrentVersion, "CsvCurrentTemplateRequired");
        Require(Name is not null && Delimiter is not null
            && Columns is { Count: <= 4096 } && Preamble is { Count: <= 200 }
            && StationSnapshots is { Count: <= 128 }, "UiInvalidTemplateStructure");
        Require(Columns.All(column => column is not null && ValidId(column.Id)
                && (column.FieldKey is null || column.FieldKey.Length <= 512)
                && column.Header is not null && column.HeaderOrder is not null && column.HeaderJoiner is not null)
            && Columns.Select(column => column.Id).Distinct(StringComparer.Ordinal).Count() == Columns.Count,
            "UiInvalidTemplateStructure");
        Require(Preamble.All(row => row is not null && ValidId(row.Id) && row.Label is not null && row.Value is not null)
            && Preamble.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() == Preamble.Count,
            "UiInvalidTemplateStructure");

        var stationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var station in StationSnapshots)
        {
            Require(station is not null && Guid.TryParse(station.StationId, out var stationId) && stationId != Guid.Empty
                && stationIds.Add(station.StationId) && station.Code is not null && station.Name is not null
                && station.Points is { Count: <= 4096 } && station.Conditions is { Count: <= 4096 }, "UiInvalidStationConfiguration");
            var pointIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var point in station.Points)
                Require(point is not null && ValidId(point.SourceId) && Guid.TryParse(point.PointId, out var pointId) && pointId != Guid.Empty
                    && pointIds.Add(point.Key) && point.Name is not null && point.ConditionLabel is not null, "UiInvalidMeasurementPoint");

            var conditionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var condition in station.Conditions)
                Require(condition is not null && TryReadStationField(ConditionPrefix + station.StationId + "|" + condition.Key,
                        out _, out var locator, out _) && (locator == Scalar || pointIds.Contains(locator)
                        || CsvTemplateConditionMetadata.ConditionCollection(locator) is not null)
                    && conditionIds.Add(condition.Key) && condition.Label is not null && condition.SourceLabel is not null
                    && condition.Unit is not null && ValidDecimals(condition.DefaultDecimals), "UiInvalidTemplateStructure");
        }
    }

    private static bool ValidId(string? value) => value is { Length: > 0 and <= 80 }
        && value[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z'
        && value.All(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.');

    private static bool ValidDelimiter(string value) => value.Length == 1 && value[0] is not ('"' or '\r' or '\n' or '\0');
    private static bool ValidJoiner(string value) => value.EnumerateRunes().Count() <= 1 && !value.Any(char.IsControl);
    private static bool ValidHeader(string value) => value.Length <= 150 && !string.IsNullOrWhiteSpace(value);
    private static bool ValidDecimals(int? value) => value is null or (>= 0 and <= 12);
    private static string Text(string key) => LangService.Instance.GetValue(key);

    private static void Require([DoesNotReturnIf(false)] bool condition, string key)
    {
        if (!condition) throw new InvalidDataException(Text(key));
    }

    public IReadOnlyList<CsvTemplateIssue> GetIssues() => GetIssues(FieldIndex());

    private Dictionary<string, CsvTemplateFieldDescriptor> FieldIndex() => GetFields().ToDictionary(field => field.Key, StringComparer.Ordinal);

    private static string TokenFieldKey(string token) => TokenFieldKeys.GetValueOrDefault(token, token);

    private IReadOnlyList<CsvTemplateIssue> GetIssues(IReadOnlyDictionary<string, CsvTemplateFieldDescriptor> fields)
    {
        var issues = new List<CsvTemplateIssue>();
        void Add(string target, string? id, string key) => issues.Add(new(target, id, Text(key)));

        if (string.IsNullOrWhiteSpace(Name)) Add("template", null, "UiEnterATemplateName");
        else if (Name.Length > 80 || !ValidDelimiter(Delimiter)) Add("template", null, "UiInvalidTemplateNameOrFileSettings");
        if (Columns.Count == 0) Add("template", null, "CsvWorkbenchNoColumns");
        foreach (var column in Columns)
        {
            if (column.FieldKey is { } key && !fields.ContainsKey(key)) Add("field", column.Id, "CsvWorkbenchUnknownField");
            if (column.FieldKey is not null && !ValidHeader(column.Header)) Add("header", column.Id, "CsvWorkbenchHeaderRequired");
            if (!HeaderOrders.Contains(column.HeaderOrder)) Add("header", column.Id, "UiInvalidColumnNameOrFormat");
            if (!ValidJoiner(column.HeaderJoiner)) Add("joiner", column.Id, "CsvWorkbenchInvalidJoiner");
            if (!ValidDecimals(column.Decimals)) Add("precision", column.Id, "CsvWorkbenchInvalidPrecision");
        }
        if (!IncludePreamble) return issues;

        foreach (var row in Preamble)
        {
            if (row.Label.Length > 200 || row.Value.Length > 2000) Add("preamble", row.Id, "UiInvalidNoteRow");
            if (HasIncompleteToken(row.Value)) Add("preamble", row.Id, "CsvWorkbenchIncompleteToken");
            foreach (var token in ReadTokens(row.Value).Distinct(StringComparer.Ordinal))
            {
                if (!fields.TryGetValue(TokenFieldKey(token), out var field))
                    issues.Add(new("preamble", row.Id, LangService.Instance.Format("CsvWorkbenchUnknownToken", token)));
                else if (!field.CanUseInPreamble) Add("preamble", row.Id, "CsvWorkbenchPreambleSource");
            }
        }
        return issues;
    }

    private static bool HasIncompleteToken(string value)
    {
        var remaining = TokenPattern.Replace(value, "");
        return remaining.Contains("{{", StringComparison.Ordinal) || remaining.Contains("}}", StringComparison.Ordinal);
    }

    private static IEnumerable<string> ReadTokens(string value) => TokenPattern.Matches(value)
        .Select(match => match.Groups[1].Value.Trim());

    public CsvDocumentTemplate Compile()
    {
        Validate();
        var fields = FieldIndex();
        var issue = GetIssues(fields).FirstOrDefault();
        if (issue is not null) throw new InvalidDataException(issue.Message);
        return CompileLayout(fields);
    }

    /// <summary>保留草稿列位置，未绑定或暂不可用的字段在预览中显示空值。</summary>
    internal CsvDocumentTemplate CompileEditorLayout(out IReadOnlyList<string> columnIds)
    {
        Validate();
        columnIds = Columns.Select(column => column.Id).ToArray();
        return CompileLayout(FieldIndex());
    }

    private CsvDocumentTemplate CompileLayout(IReadOnlyDictionary<string, CsvTemplateFieldDescriptor> fields)
    {
        var output = new CsvDocumentTemplate
        {
            SplitChar = ValidDelimiter(Delimiter) ? Delimiter : ",",
            Designer = Json()
        };
        if (IncludePreamble)
            foreach (var row in Preamble)
                output.PreambleRows.Add([new() { Text = row.Label }, CompilePreamble(row.Value, fields)]);

        foreach (var column in Columns)
        {
            var source = column.FieldKey is { } key ? fields.GetValueOrDefault(key) : null;
            output.Columns.Add(new()
            {
                Header = BuildHeader(column, source, normalize: true),
                Value = source is null ? new() : CompileField(source, column.Decimals)
            });
        }
        return output;
    }

    private static CsvValueBinding CompileField(CsvTemplateFieldDescriptor source, int? decimals)
    {
        var digits = ValidDecimals(decimals) ? decimals ?? source.DefaultDecimals : source.DefaultDecimals;
        var format = source.IsNumeric && digits.HasValue ? "F" + digits.Value.ToString(CultureInfo.InvariantCulture) : source.Binding.Format;
        if (source.Kind == CsvTemplateFieldKind.Condition)
            return new() { Text = FormatCondition(source.ConditionValue, format) };
        var binding = source.Binding;
        return new()
        {
            Source = binding.Source, Path = binding.Path, TestKey = binding.TestKey,
            CollectionPath = binding.CollectionPath, ItemKey = binding.ItemKey, Format = format
        };
    }

    private static string FormatCondition(JValue? condition, string format)
    {
        var value = condition?.Value;
        return value is IFormattable formattable && format.Length > 0
            ? formattable.ToString(format, CultureInfo.InvariantCulture) ?? ""
            : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }

    private static CsvValueBinding CompilePreamble(string expression, IReadOnlyDictionary<string, CsvTemplateFieldDescriptor> fields)
    {
        if (HasIncompleteToken(expression)) return new();
        var parts = new List<CsvValueBinding>();
        var start = 0;
        foreach (Match match in TokenPattern.Matches(expression))
        {
            var key = TokenFieldKey(match.Groups[1].Value.Trim());
            if (!fields.TryGetValue(key, out var field) || !field.CanUseInPreamble
                || field.Kind == CsvTemplateFieldKind.Condition && field.ConditionValue?.Value is null)
                return new();

            if (match.Index > start) parts.Add(new() { Text = expression[start..match.Index] });
            parts.Add(CompileField(field, null));
            start = match.Index + match.Length;
        }
        if (parts.Count == 0) return new() { Text = expression };
        if (start < expression.Length) parts.Add(new() { Text = expression[start..] });
        return parts.Count == 1 ? parts[0] : new() { Parts = parts };
    }

    public string? CheckSources(CsvTemplateCatalog catalog)
    {
        var current = Parse(Json());
        current.CaptureSources(catalog);
        return current.GetIssues().FirstOrDefault()?.Message;
    }

    public IEnumerable<string> ReferencedFieldKeys() => Columns.Select(column => column.FieldKey).OfType<string>()
        .Concat(IncludePreamble ? Preamble.SelectMany(row => ReadTokens(row.Value)) : [])
        .Distinct(StringComparer.Ordinal);

    /// <summary>拆解结果列和条件字段的稳定工位键，用于型号复制和依赖检查。</summary>
    public static bool TryReadStationField(string key, out string stationId, out string locator, out string member)
    {
        var value = key.StartsWith(ConditionPrefix, StringComparison.Ordinal) ? key[ConditionPrefix.Length..] : key;
        var parts = value.Split('|');
        if (parts.Length == 3 && Guid.TryParse(parts[0], out var id) && id != Guid.Empty
            && parts[1].Length != 0 && parts[2].Length != 0)
        {
            stationId = parts[0];
            locator = parts[1];
            member = parts[2];
            return true;
        }
        stationId = locator = member = "";
        return false;
    }

    /// <summary>复制型号时同时更新绑定字段和文件开头的工位占位符。</summary>
    public void Remap(IReadOnlyDictionary<Guid, Guid> ids)
    {
        string NewId(string id) => Guid.TryParse(id, out var oldId) && ids.TryGetValue(oldId, out var replacement)
            ? replacement.ToString("D") : id;

        string RemapField(string key)
        {
            if (!TryReadStationField(key, out var station, out var locator, out var member)) return key;
            var prefix = key.StartsWith(ConditionPrefix, StringComparison.Ordinal) ? ConditionPrefix : "";
            return $"{prefix}{NewId(station)}|{locator}|{member}";
        }

        foreach (var station in StationSnapshots) station.StationId = NewId(station.StationId);
        foreach (var column in Columns)
            if (column.FieldKey is { } key) column.FieldKey = RemapField(key);
        foreach (var row in Preamble)
            row.Value = TokenPattern.Replace(row.Value, match =>
            {
                var key = match.Groups[1].Value.Trim();
                var replacement = RemapField(key);
                return replacement == key ? match.Value : BindingExpression(replacement);
            });
    }
}

public enum CsvTemplateFieldKind { Document, Chip, Condition, Result }

/// <summary>从当前模板数据源生成的字段和取值定位方式。</summary>
public sealed record CsvTemplateFieldDescriptor(string Key, string Label, string GroupKey, string GroupLabel, string SourceLabel,
    string Unit, CsvTemplateFieldKind Kind, bool IsNumeric, string DefaultHeader, int? DefaultDecimals,
    CsvValueBinding Binding, string? StationId = null, string StationPrefix = "", string ConditionLabel = "",
    JValue? ConditionValue = null)
{
    public bool CanUseInPreamble => Kind is CsvTemplateFieldKind.Document or CsvTemplateFieldKind.Condition;
    public bool CanUseStationPrefix => StationId is not null;
    public bool CanUseCondition => !string.IsNullOrWhiteSpace(ConditionLabel);
    internal CsvPointSnapshot? CatalogPoint { get; init; }
}

public sealed record CsvTemplateIssue(string Target, string? Id, string Message);

public sealed class CsvStationSnapshot
{
    public string StationId { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public List<CsvPointSnapshot> Points { get; set; } = [];
    public List<CsvTemplateCondition> Conditions { get; set; } = [];
}

public sealed class CsvPointSnapshot
{
    public string SourceId { get; set; } = "";
    public string PointId { get; set; } = "";
    public string Name { get; set; } = "";
    public string ConditionLabel { get; set; } = "";
    [JsonIgnore] public string Key => $"{SourceId}/{PointId}";
}

/// <summary>条件身份由稳定点位或属性路径组成，值取自本次预览或任务的工位配置。</summary>
public sealed record CsvTemplateCondition(string Key, string Label, string SourceLabel, string Unit, JValue? Value,
    int? DefaultDecimals = null)
{
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string? DefaultHeader { get; init; }
}

public sealed class CsvTemplateColumn
{
    [JsonProperty("id")] public string Id { get; set; } = "col-" + Guid.NewGuid().ToString("N");
    [JsonProperty("fieldKey")] public string? FieldKey { get; set; }
    [JsonProperty("header")] public string Header { get; set; } = "";
    [JsonProperty("includeStationPrefix")] public bool IncludeStationPrefix { get; set; }
    [JsonProperty("includePointCondition")] public bool IncludePointCondition { get; set; }
    [JsonProperty("headerOrder")] public string HeaderOrder { get; set; } = CsvTemplateDefinition.HeaderOrders[0];
    [JsonProperty("headerJoiner")] public string HeaderJoiner { get; set; } = "_";
    [JsonProperty("decimals")] public int? Decimals { get; set; }
}

public sealed class CsvTemplatePreambleRow
{
    [JsonProperty("id")] public string Id { get; set; } = "row-" + Guid.NewGuid().ToString("N");
    [JsonProperty("label")] public string Label { get; set; } = "";
    [JsonProperty("value")] public string Value { get; set; } = "";
}
