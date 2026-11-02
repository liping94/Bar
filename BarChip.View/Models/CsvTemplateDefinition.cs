using BarChip.View.Services.Csv;
using System.Globalization;
using System.IO;
using System.Reflection;
using BarChip.Common.Models;
using FileOperation.Csv;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.View.Models;

/// <summary>
/// 保存 CSV 模板的共用指标、工位快照、拖拽顺序和表头覆盖。
/// </summary>
public sealed class CsvTemplateDefinition
{
    /// <summary>
    /// 用于识别分组模板格式的类型标记。
    /// </summary>
    [JsonProperty("kind")] public string Kind { get; set; } = "bar-csv-resultitem-template";
    /// <summary>
    /// 分组模板编辑定义的结构版本。
    /// </summary>
    public const int CurrentVersion = 5;
    [JsonProperty("version")] public int Version { get; set; } = CurrentVersion;
    /// <summary>
    /// 名称。
    /// </summary>
    [JsonProperty("name")] public string Name { get; set; } = Language.LangService.Instance.GetValue("UiMultiStationTestReport");
    /// <summary>
    /// 可复用的公共字段定义。
    /// </summary>
    [JsonProperty("publicFields")] public List<CsvPublicDefinition> PublicFields { get; set; } = [];
    /// <summary>
    /// 文件说明区使用的字段键。
    /// </summary>
    [JsonProperty("fileFields")] public List<string> FileFields { get; set; } = ["BarId", "Batch", "Tester", "TestStartTime"];
    /// <summary>
    /// 每行输出的公共字段键。
    /// </summary>
    [JsonProperty("common")] public List<string> Common { get; set; } = ["ChipNumber", "SlotNumber"];
    /// <summary>
    /// 工位集合。
    /// </summary>
    [JsonProperty("stations")] public List<string> Stations { get; set; } = [];
    /// <summary>
    /// 共用的输出指标键。
    /// </summary>
    [JsonProperty("metrics")] public List<string> Metrics { get; set; } = AllMetrics.Take(1).Select(m => m.Id).ToList();
    /// <summary>
    /// 模板编制时的工位和测量点快照。
    /// </summary>
    [JsonProperty("stationSnapshots")] public List<CsvStationSnapshot> StationSnapshots { get; set; } = [];
    /// <summary>
    /// 最终输出列的全局顺序。
    /// </summary>
    [JsonProperty("columnOrder")] public List<string> ColumnOrder { get; set; } = [];
    /// <summary>
    /// 各列的表头和格式覆盖值。
    /// </summary>
    [JsonProperty("overrides")] public Dictionary<string, CsvColumnOverride> Overrides { get; set; } = [];
    /// <summary>
    /// 默认小数位数。
    /// </summary>
    [JsonProperty("decimals")] public string Decimals { get; set; } = "3";
    /// <summary>
    /// 默认列名生成方式。
    /// </summary>
    [JsonProperty("naming")] public string Naming { get; set; } = "code";
    /// <summary>
    /// 数组显示序号的起始值。
    /// </summary>
    [JsonProperty("arrayStartIndex")] public int ArrayStartIndex { get; set; }
    /// <summary>
    /// 是否在列名中添加工位前缀。
    /// </summary>
    [JsonProperty("useStationPrefix")] public bool UseStationPrefix { get; set; } = true;
    /// <summary>
    /// 是否在列名中显示测量条件。
    /// </summary>
    [JsonProperty("showCondition")] public bool ShowCondition { get; set; } = true;
    /// <summary>
    /// 说明区与数据表之间是否保留空行。
    /// </summary>
    [JsonProperty("blank")] public bool Blank { get; set; } = true;
    /// <summary>
    /// CSV 字段分隔符。
    /// </summary>
    [JsonProperty("delimiter")] public string Delimiter { get; set; } = ",";
    /// <summary>
    /// 文件说明行集合。
    /// </summary>
    [JsonProperty("notes")] public List<CsvNote> Notes { get; set; } = [];

    // 字段身份、说明、导出名称和单位统一读取 ExportName，集合信息仅用于定位点位结果。
    public static readonly CsvMetric[] AllMetrics = ResultExportMetadata.Describe(typeof(ResultItem))
        .Select(m => new CsvMetric(m.Key, m.DisplayName, m.ExportName, m.Unit,
            m.MemberPath, m.Collection?.PropertyPath, m.Collection?.SourceId)
        {
            DefaultFormat = GradeMetadata.IsNumber(m.ValueType) ? null
                : m.ValueType == typeof(DateTime) || m.ValueType == typeof(DateTimeOffset)
                    ? "yyyy-MM-dd HH:mm:ss" : "raw"
        }).ToArray();

    public static readonly string[] Formats = ["raw", "0", "1", "2", "3", "4", "5", "6", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "O"];

    /// <summary>
    /// 根据当前工位条件创建初始模板编辑定义。
    /// </summary>
    /// <param name="catalog">动作或配置目录。</param>
    /// <returns>用于分组编辑的模板定义。</returns>
    public static CsvTemplateDefinition Create(CsvTemplateCatalog catalog) => new()
    { StationSnapshots = Conditions(catalog), Stations = catalog.Stations.Select(s => s.Key).ToList() };
    /// <summary>
    /// 生成测量点在列标题中使用的条件说明。
    /// </summary>
    /// <param name="catalog">动作或配置目录。</param>
    /// <returns>包含名称、稳定标识和测量点的工位快照集合。</returns>
    public static List<CsvStationSnapshot> Conditions(CsvTemplateCatalog catalog) => catalog.Stations.Select(s => new CsvStationSnapshot
    {
        StationId = s.Key, Name = s.Label, Code = string.IsNullOrWhiteSpace(s.Prefix) ? s.Label : s.Prefix,
        Points = s.Groups.Select(g => new CsvPointSnapshot
        { SourceId = g.SourceId, PointId = g.Key, Name = g.Label, ConditionLabel = g.ConditionLabel }).ToList()
    }).ToList();
    /// <summary>
    /// 将模板编辑定义序列化为 JSON。
    /// </summary>
    /// <returns>当前模板编辑定义的 JSON 文本。</returns>
    public JObject Json() => JObject.FromObject(this);
    /// <summary>
    /// 解析并校验分组定义的结构，保留当前模型中暂不可用的字段引用。
    /// </summary>
    /// <param name="json">JSON 配置内容。</param>
    /// <returns>从 JSON 还原并验证的模板编辑定义。</returns>
    public static CsvTemplateDefinition Parse(JObject json)
    {
        // 先检查存储格式，避免把不支持的旧模板误报为模型属性缺失。
        Require(json.Value<string>("kind") == "bar-csv-resultitem-template"
            && json["version"]?.Type == JTokenType.Integer && json.Value<int>("version") == CurrentVersion,
            Language.LangService.Instance.GetValue("CsvCurrentTemplateRequired"));
        var value = json.ToObject<CsvTemplateDefinition>(JsonSerializer.Create(new() { TypeNameHandling = TypeNameHandling.None,
            ObjectCreationHandling = ObjectCreationHandling.Replace, MissingMemberHandling = MissingMemberHandling.Error, MaxDepth = 32 })) ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiTemplateIsEmpty"));
        value.Validate(); return value;
    }
    /// <summary>
    /// 枚举模板保存的指标列键，包括暂时取消选择的列设置。
    /// </summary>
    private IEnumerable<string> ReferencedColumns() => ColumnOrder.Concat(Overrides.Keys)
        .Where(key => !key.StartsWith("common|", StringComparison.Ordinal));
    /// <summary>
    /// 按当前导出清单查找不存在或已改变标量/点位来源的指标，不修改模板。
    /// </summary>
    /// <returns>需要操作员处理的指标名称。</returns>
    public IReadOnlyList<string> GetUnavailableMetrics()
    {
        var available = AllMetrics.ToDictionary(metric => metric.Id, StringComparer.Ordinal);
        return Metrics
            .Where(id => !available.ContainsKey(id))
            .Concat(ReferencedColumns().Select(key => key.Split('|'))
                .Where(parts => !available.TryGetValue(parts[2], out var metric) || metric.Point != (parts[1] != "scalar")
                    || metric.Point && !parts[1].StartsWith(metric.SourceId + "/", StringComparison.Ordinal))
                .Select(parts => parts[2])).Distinct(StringComparer.Ordinal).ToArray();
    }
    /// <summary>
    /// 仅在操作员明确要求时移除失效指标；调用方通过草稿历史支持撤销。
    /// </summary>
    public void RemoveUnavailableMetrics()
    {
        var unavailable = GetUnavailableMetrics().ToHashSet(StringComparer.Ordinal);
        bool RemoveColumn(string key) => !key.StartsWith("common|", StringComparison.Ordinal) && unavailable.Contains(key.Split('|')[2]);
        Metrics.RemoveAll(unavailable.Contains);
        ColumnOrder.RemoveAll(RemoveColumn);
        foreach (var key in Overrides.Keys.Where(RemoveColumn).ToArray()) Overrides.Remove(key);
    }
    /// <summary>
    /// 检查模板约束，不满足时报告配置错误。
    /// </summary>
    /// <param name="condition">测试条件。</param>
    /// <param name="message">提示或日志消息。</param>
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
    /// <summary>
    /// 检查或生成文本内容。
    /// </summary>
    /// <param name="s">当前处理的条目。</param>
    /// <param name="max">上限值。</param>
    /// <param name="empty">是否允许空配置。</param>
    /// <returns>检查或生成文本内容是否成功。</returns>
    private static bool Text(string? s, int max, bool empty = false) => s is not null && s.Length <= max && (empty || !string.IsNullOrWhiteSpace(s));
    /// <summary>
    /// 验证属性访问路径的格式。
    /// </summary>
    /// <param name="s">当前处理的条目。</param>
    /// <returns>验证属性访问路径的格式是否成功。</returns>
    private static bool Path(string? s) => Text(s, 180) && s!.Split('.').Length <= 5 && s.Split('.').All(p => p.Length > 0
        && (char.IsLetter(p[0]) || p[0] == '_') && p.All(c => char.IsLetterOrDigit(c) || c == '_') && p is not "__proto__" and not "constructor" and not "prototype");
    /// <summary>
    /// 验证所选键是否均属于允许范围且不重复。
    /// </summary>
    /// <param name="values">值集合。</param>
    /// <param name="allowed">允许使用的键集合。</param>
    private static void Selection(List<string>? values, IEnumerable<string> allowed)
    { Require(values is not null && values.Distinct().Count() == values.Count && values.All(allowed.Contains), Language.LangService.Instance.GetValue("UiTemplateContainsDuplicateOrMissingSelections")); }
    /// <summary>
    /// 指标只保存属性标识；结构校验不依赖当前结果模型是否仍有这个属性。
    /// </summary>
    private static bool StableId(string? id) => id is not null && System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-zA-Z][a-zA-Z0-9_.-]{0,79}$");
    private static bool MetricId(string? id) => id is not null && id.Split('/').Length is 1 or 2 && id.Split('/').All(StableId);
    /// <summary>
    /// 检查指标名称格式和重复选择，不检查模型成员。
    /// </summary>
    private static void MetricSelection(List<string>? values) => Require(values is not null
        && values.Distinct().Count() == values.Count && values.All(MetricId), Language.LangService.Instance.GetValue("UiInvalidOrDuplicateMetricName"));
    /// <summary>
    /// 校验列键的格式及模板内部工位/点位引用，不读取结果模型。
    /// </summary>
    internal bool IsColumnKeyValid(string? key, bool allowCommon = true)
    {
        if (key is null) return false;
        var parts = key.Split('|');
        if (parts.Length == 2 && parts[0] == "common")
            return allowCommon && (CsvPublicFieldCatalog.Find(parts[1]) is not null || PublicFields.Any(field => field.Id == parts[1]));
        if (parts.Length != 3 || !MetricId(parts[2])) return false;
        var station = StationSnapshots.FirstOrDefault(snapshot => snapshot.StationId == parts[0]);
        return station is not null && (parts[1] == "scalar" || station.Points.Any(point => point.Key == parts[1]));
    }
    /// <summary>
    /// 检查列集合的重复键及内部引用，可限定到指定工位。
    /// </summary>
    private void ColumnSelection(List<string>? values, bool allowCommon = true, string? station = null) => Require(values is not null
        && values.Distinct().Count() == values.Count && values.All(key => IsColumnKeyValid(key, allowCommon)
            && (station is null || key.StartsWith(station + "|", StringComparison.Ordinal))), Language.LangService.Instance.GetValue("UiTemplateContainsDuplicateOrInvalidColumnReferences"));
    /// <summary>
    /// 只检查模板结构及内部引用。属性可用性在预览、保存和导出时单独检查。
    /// </summary>
    public void Validate()
    {
        Require(Kind == "bar-csv-resultitem-template" && Version == CurrentVersion, Language.LangService.Instance.GetValue("CsvCurrentTemplateRequired"));
        Require(ArrayStartIndex >= 0, Language.LangService.Instance.GetValue("UiArrayStartIndexMustBeANonNegativeInteger"));
        Require(Text(Name, 80, true) && Formats.Take(8).Contains(Decimals) && new[] { "code", "label", "suffix" }.Contains(Naming)
            && new[] { ",", ";", "\t" }.Contains(Delimiter), Language.LangService.Instance.GetValue("UiInvalidTemplateNameOrFileSettings"));
        Require(PublicFields is { Count: <= 60 } && Notes is { Count: <= 40 } && StationSnapshots is { Count: <= 128 }
            && Overrides is not null, Language.LangService.Instance.GetValue("UiInvalidTemplateStructure"));
        foreach (var f in PublicFields)
            Require(f is not null && Text(f.Label, 80)
                && (f.IsLiteral ? f.Id.StartsWith("custom-") && Guid.TryParse(f.Id[7..], out _) && Text(f.Text, 2000, true)
                    : CsvPublicFieldCatalog.Find(f.Id) is not null), Language.LangService.Instance.GetValue("UiInvalidCommonFieldDefinition"));
        Require(PublicFields.Select(f => f.Id).Distinct().Count() == PublicFields.Count, Language.LangService.Instance.GetValue("UiDuplicateCommonFieldID"));
        foreach (var s in StationSnapshots)
        {
            Require(s is not null && Guid.TryParse(s.StationId, out _) && Text(s.Code, 80) && Text(s.Name, 120)
                && s.Points is { Count: <= 256 }, Language.LangService.Instance.GetValue("UiInvalidStationConfiguration"));
            foreach (var p in s.Points) Require(p is not null && Guid.TryParse(p.PointId, out var pointId) && pointId != Guid.Empty && StableId(p.SourceId) && Text(p.Name, 180, true) && Text(p.ConditionLabel, 2000, true), Language.LangService.Instance.GetValue("UiInvalidMeasurementPoint"));
            Require(s.Points.Select(p => p.Key).Distinct().Count() == s.Points.Count, Language.LangService.Instance.GetValue("UiDuplicateMeasurementPointIdentity"));
        }
        var stationIds = StationSnapshots.Select(s => s.StationId).ToArray();
        Require(stationIds.Distinct().Count() == stationIds.Length, Language.LangService.Instance.GetValue("UiDuplicateStationIdentity"));
        var fields = CsvPublicFieldCatalog.Fields.Select(field => field.Id).Concat(PublicFields.Select(f => f.Id)).Distinct().ToArray();
        Selection(Stations, stationIds); MetricSelection(Metrics); Selection(Common, fields);
        Selection(FileFields, fields.Where(id => CsvPublicFieldCatalog.Find(id)?.PerChip != true));
        foreach (var id in FileFields)
        {
            Require(CsvPublicFieldCatalog.Find(id)?.PerChip != true, Language.LangService.Instance.GetValue("UiChipFieldsCanOnlyAppearInDataRows"));
        }
        ColumnSelection(ColumnOrder);
        foreach (var (key, item) in Overrides)
            Require(IsColumnKeyValid(key) && item is not null
                && (item.Header is null || Text(item.Header, 150, true)) && (item.Format is null || Formats.Contains(item.Format)), Language.LangService.Instance.GetValue("UiInvalidColumnNameOrFormat"));
        foreach (var note in Notes) Require(note is not null && Text(note.Label, 200) && Text(note.Value, 500, true), Language.LangService.Instance.GetValue("UiInvalidNoteRow"));
    }
    /// <summary>
    /// 根据工位、测量点和指标生成稳定输出列键。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <param name="point">测量点。</param>
    /// <param name="metric">测试指标。</param>
    /// <returns>根据工位、测量点和指标生成稳定输出列键。</returns>
    public static string Key(string station, string? point, string metric) => $"{station}|{point ?? "scalar"}|{metric}";
    /// <summary>
    /// 解析公共字段的显示名称和取值绑定。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>公共字段的显示标签和取值绑定。</returns>
    private (string Label, CsvValueBinding Binding) Public(string id)
    {
        var custom = PublicFields.FirstOrDefault(f => f.Id == id);
        if (custom?.IsLiteral == true) return (custom.Label, new() { Source = CsvValueSource.Literal, Text = custom.Text });
        var field = CsvPublicFieldCatalog.Find(id) ?? throw new InvalidDataException(Language.LangService.Instance.GetValue("UiInvalidCommonFieldDefinition"));
        return (custom?.Label ?? field.Label, field.Binding);
    }
    /// <summary>
    /// 将编辑器的格式选项转换为 .NET 数值格式字符串。
    /// </summary>
    /// <param name="format">值的输出格式。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(string? format) => format is null or "raw" ? "" : int.TryParse(format, out _) ? "F" + format : format;
    /// <summary>
    /// 将公共字段、共用指标及工位顺序展开为最终 CSV 输出模板。
    /// </summary>
    /// <returns>经过验证的完整 CSV 文件模板。</returns>
    public CsvDocumentTemplate Compile() => Compile(out _);
    /// <summary>
    /// 将公共字段、共用指标及工位顺序展开为最终 CSV 输出模板。
    /// </summary>
    /// <param name="columnKeys">当前列键集合。</param>
    /// <returns>经过验证的完整 CSV 文件模板。</returns>
    public CsvDocumentTemplate Compile(out IReadOnlyList<string> columnKeys)
    {
        Validate();
        var unavailable = GetUnavailableMetrics();
        Require(unavailable.Count == 0, Language.LangService.Instance.GetValue("UiMetricUnavailableSelectAgainOrRemove") + string.Join("、", unavailable));
        return CompileEditorLayout(out columnKeys);
    }
    /// <summary>
    /// 为编辑器生成可用列的布局。失效引用仍留在定义中，不能用此布局保存或导出。
    /// </summary>
    /// <param name="columnKeys">可用列的稳定键。</param>
    /// <returns>供编辑器显示的列布局。</returns>
    internal CsvDocumentTemplate CompileEditorLayout(out IReadOnlyList<string> columnKeys)
    {
        Validate(); var template = new CsvDocumentTemplate { SplitChar = Delimiter, Designer = Json() };
        var unavailable = GetUnavailableMetrics().ToHashSet(StringComparer.Ordinal);
        var entriesByKey = new Dictionary<string, CsvDocumentColumn>();
        foreach (var id in FileFields) { var field = Public(id); template.PreambleRows.Add([new() { Text = field.Label }, field.Binding]); }
        foreach (var note in Notes) template.PreambleRows.Add(note.Value.Length == 0 ? [new() { Text = note.Label }] : [new() { Text = note.Label }, new() { Text = note.Value }]);
        if (Blank) template.PreambleRows.Add([]);
        foreach (var id in Common)
        {
            var field = Public(id); Overrides.TryGetValue("common|" + id, out var edit);
            if (edit?.Format is not null) field.Binding.Format = Format(edit.Format);
            entriesByKey.Add("common|" + id, new() { Header = edit?.Header ?? field.Label, Value = field.Binding });
        }
        // 已排过的工位先沿用列中的身份顺序；未输出过的工位再按选择顺序补充。
        var stationOrder = ColumnOrder.Where(key => !key.StartsWith("common|", StringComparison.Ordinal))
            .Select(ColumnGroup).Concat(Stations).Distinct().Where(Stations.Contains);
        foreach (var id in stationOrder)
        {
            var station = StationSnapshots.Single(s => s.StationId == id);
            var metrics = AllMetrics.Where(m => !unavailable.Contains(m.Id) && Metrics.Contains(m.Id)).ToArray();
            var points = station.Points;
            var entries = metrics.Where(m => !m.Point).Select(m => (Metric: m, Point: (CsvPointSnapshot?)null))
                .Concat(points.SelectMany(p => metrics.Where(m => m.SourceId == p.SourceId).Select(m => (Metric: m, Point: (CsvPointSnapshot?)p)))).ToArray();
            var columns = new Dictionary<string, CsvDocumentColumn>();
            foreach (var (metric, point) in entries)
            {
                var key = Key(id, point?.Key, metric.Id);
                Overrides.TryGetValue(key, out var edit);
                var condition = point is null || !ShowCondition ? "" : point.Label();
                var name = Naming == "label" ? metric.Label : metric.ExportName;
                // 起始索引只影响表头编号；切换指标、移动列或结果数组乱序不改变点位编号。
                // 字段名称由 ExportName 明确声明，不再自动添加集合 Id 或集合标题。
                if (point is not null) name += ((long)ArrayStartIndex + station.Points.Where(p => p.SourceId == point.SourceId).ToList().IndexOf(point)).ToString(CultureInfo.InvariantCulture);
                var stationCode = UseStationPrefix ? station.Code : "";
                var parts = Naming == "suffix" ? new[] { name, condition, stationCode } : new[] { stationCode, name, condition };
                columns.Add(key, new() { Header = edit?.Header ?? string.Join("_", parts.Where(p => p.Length > 0)), Value = new()
                { Source = CsvValueSource.Test, TestKey = id, Path = point is null ? "Result." + metric.MemberPath : metric.MemberPath,
                    CollectionPath = point is null ? "" : "Result." + metric.CollectionPath, ItemKey = point?.PointId ?? "",
                    Format = Format(edit?.Format ?? metric.DefaultFormat ?? Decimals) } });
            }
            foreach (var (key, column) in columns) entriesByKey.Add(key, column);
        }
        columnKeys = ResolveColumnOrder(entriesByKey.Keys.ToArray());
        template.Columns.AddRange(columnKeys.Select(key => entriesByKey[key]));
        return template;
    }
    /// <summary>
    /// 根据已保存顺序排列当前有效输出列。
    /// </summary>
    /// <param name="defaults">默认选择的键集合。</param>
    /// <returns>按最终输出顺序排列的稳定列键。</returns>
    private IReadOnlyList<string> ResolveColumnOrder(IReadOnlyList<string> defaults)
    {
        var active = defaults.ToHashSet(StringComparer.Ordinal);
        return MergeColumnOrder(defaults).Where(active.Contains).ToArray();
    }

    /// <summary>按稳定工位身份合并新增列，隐藏列保留原位置，不借用显示标题进行排序。</summary>
    private List<string> MergeColumnOrder(IReadOnlyList<string> defaults)
    {
        var order = ColumnOrder.ToList();
        foreach (var key in defaults)
        {
            if (order.Contains(key)) continue;
            var siblings = defaults.Where(item => ColumnGroup(item) == ColumnGroup(key)).ToList();
            var index = siblings.IndexOf(key);
            var previous = siblings.Take(index).LastOrDefault(order.Contains);
            var following = siblings.Skip(index + 1).FirstOrDefault(order.Contains);
            var related = order.LastOrDefault(item => ColumnGroup(item) == ColumnGroup(key));
            if (previous is not null) order.Insert(order.IndexOf(previous) + 1, key);
            else if (following is not null) order.Insert(order.IndexOf(following), key);
            else if (related is not null) order.Insert(order.IndexOf(related) + 1, key);
            else
            {
                var prior = defaults.TakeWhile(item => item != key).LastOrDefault(order.Contains);
                var next = defaults.SkipWhile(item => item != key).Skip(1).FirstOrDefault(order.Contains);
                order.Insert(prior is not null ? order.IndexOf(prior) + 1 : next is not null ? order.IndexOf(next) : order.Count, key);
            }
        }
        return order;
    }

    private static string ColumnGroup(string key) => key.Split('|')[0];

    /// <summary>相对另一列插入，使用完整顺序同时保留暂未输出的列。</summary>
    public void MoveColumnRelative(string key, string targetKey, bool after)
    {
        CompileEditorLayout(out var keys);
        if (key == targetKey || !keys.Contains(key) || !keys.Contains(targetKey)) return;
        var order = MergeColumnOrder(keys);
        order.Remove(key);
        order.Insert(order.IndexOf(targetKey) + (after ? 1 : 0), key);
        ColumnOrder = order;
    }

    /// <summary>整组拖拽工位；组内顺序、隐藏列和所有列绑定均保持不变。</summary>
    public void MoveStationGroup(string sourceId, string targetId, bool after)
    {
        if (sourceId == targetId || !Stations.Contains(sourceId) || !Stations.Contains(targetId)) return;
        CompileEditorLayout(out var keys);
        if (!keys.Any(key => ColumnGroup(key) == sourceId) || !keys.Any(key => ColumnGroup(key) == targetId)) return;
        var order = MergeColumnOrder(keys);
        var moving = order.Where(key => ColumnGroup(key) == sourceId).ToArray();
        order.RemoveAll(key => ColumnGroup(key) == sourceId);
        var target = after ? order.FindLastIndex(key => ColumnGroup(key) == targetId) + 1
            : order.FindIndex(key => ColumnGroup(key) == targetId);
        order.InsertRange(target, moving);
        ColumnOrder = order;
        Stations.Remove(sourceId);
        Stations.Insert(Stations.IndexOf(targetId) + (after ? 1 : 0), sourceId);
    }
    /// <summary>
    /// 设置最终输出列的全局顺序。
    /// </summary>
    /// <param name="keys">稳定键集合或映射。</param>
    public void SetColumnOrder(IEnumerable<string> keys)
    {
        var values = keys.ToArray(); var active = values.ToHashSet(); var pending = new Queue<string>(values);
        var order = ColumnOrder.Select(key => active.Contains(key) ? pending.Dequeue() : key).ToList();
        order.AddRange(pending); ColumnOrder = order;
    }
    /// <summary>
    /// 将指定列放到目标列前后的位置。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="position">坐标轴位置。</param>
    public void PlaceColumn(string key, int position)
    {
        CompileEditorLayout(out var keys); var order = keys.ToList();
        if (!order.Remove(key)) return;
        order.Insert(Math.Clamp(position - 1, 0, order.Count), key); SetColumnOrder(order);
    }
    /// <summary>
    /// 检查模板引用的公共来源和属性是否仍然有效。
    /// </summary>
    /// <param name="catalog">动作或配置目录。</param>
    /// <returns>失效来源的说明；全部可用时为空文本。</returns>
    public string? CheckSources(CsvTemplateCatalog catalog)
    {
        var unavailable = GetUnavailableMetrics();
        if (unavailable.Count > 0) return Language.LangService.Instance.GetValue("UiMetricUnavailable") + string.Join("、", unavailable)
            + Language.LangService.Instance.GetValue("UiTheOriginalConfigurationIsRetainedTheseColumnsAreExcluded");
        if (string.IsNullOrWhiteSpace(Name)) return Language.LangService.Instance.GetValue("UiEnterATemplateName");
        foreach (var id in Stations)
        {
            var live = Conditions(catalog).FirstOrDefault(s => s.StationId == id); var saved = StationSnapshots.Single(s => s.StationId == id);
            if (live is null) return saved.Code + Language.LangService.Instance.GetValue("UiStationIsUnavailableDeselectItAndSelectAStation");
            if (live.Signature != saved.Signature) return saved.Code + Language.LangService.Instance.GetValue("UiTestConditionsHaveChangedSyncTheTestConditions");
        }
        var template = Compile();
        foreach (var b in template.PreambleRows.SelectMany(r => r).Concat(template.Columns.Select(c => c.Value)).Where(b => b.Source is CsvValueSource.Document or CsvValueSource.Common))
            if (!catalog.PublicFields.Any(f => f.Source == b.Source && f.Path == b.Path)) return Language.LangService.Instance.GetValue("UiCommonSourceNotFoundSelectAgain") + b.Path;
        return null;
    }
    /// <summary>
    /// 在复制型号后将模板中的工位和测量点引用映射到新标识。
    /// </summary>
    /// <param name="ids">旧标识到新标识的映射。</param>
    public void Remap(IReadOnlyDictionary<Guid, Guid> ids)
    {
        string Id(string id) => ids.TryGetValue(Guid.Parse(id), out var replacement) ? replacement.ToString("D") : id;
        string Column(string key) { var parts = key.Split('|'); if (parts[0] != "common") parts[0] = Id(parts[0]); return string.Join("|", parts); }
        Stations = Stations.Select(Id).ToList(); foreach (var station in StationSnapshots) station.StationId = Id(station.StationId);
        ColumnOrder = ColumnOrder.Select(Column).ToList();
        Overrides = Overrides.ToDictionary(k => Column(k.Key), k => k.Value);
    }
}
/// <summary>
/// 允许输出的结果指标。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Label">显示标签。</param>
/// <param name="ExportName">指标导出名称。</param>
/// <param name="Unit">数值单位。</param>
/// <param name="Point">测量点。</param>
public sealed record CsvMetric(string Id, string Label, string ExportName, string Unit,
    string MemberPath, string? CollectionPath, string? SourceId)
{
    /// <summary>非数值字段使用自己的默认格式，避免字符串和日期套用全局小数位数。</summary>
    public string? DefaultFormat { get; init; }

    /// <summary>
    /// 当前选择标签。
    /// </summary>
    public bool Point => CollectionPath is not null;
    // 仅选择列表翻译元数据；Label 和 ExportName 仍保留原始导出定义。
    public string SelectionLabel => Label == ExportName ? ExportName
        : $"{Language.LangService.Instance.TranslateDisplay(Label)} ({ExportName})";
}
public sealed class CsvStationSnapshot
{
    /// <summary>
    /// 工位的稳定标识。
    /// </summary>
    public string StationId { get; set; } = "";
    /// <summary>
    /// 模板快照中的工位编码。
    /// </summary>
    public string Code { get; set; } = "";
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set; } = "";
    /// <summary>
    /// 测量点集合。
    /// </summary>
    public List<CsvPointSnapshot> Points { get; set; } = [];
    // 配置点的顺序决定表头索引，配置重排后也需要同步；取值依然使用 PointId。
    /// <summary>
    /// 用于比较内容是否变化的签名。
    /// </summary>
    [JsonIgnore] public string Signature => JsonConvert.SerializeObject(new { Code, Name, Points = Points.Select(p => new { p.SourceId, p.PointId, p.Name, p.ConditionLabel }) });
}
/// <summary>模板只保存来源、点身份和说明，不复制专用条件字段。</summary>
public sealed class CsvPointSnapshot
{
    public string SourceId { get; set; } = "";
    public string PointId { get; set; } = "";
    public string Name { get; set; } = "";
    public string ConditionLabel { get; set; } = "";
    [JsonIgnore] public string Key => $"{SourceId}/{PointId}";
    public string Label() => string.IsNullOrWhiteSpace(ConditionLabel) ? Name : ConditionLabel;
}
public sealed class CsvPublicDefinition
{
    /// <summary>
    /// 稳定标识。
    /// </summary>
    [JsonProperty("id")] public string Id { get; set; } = "custom-" + Guid.NewGuid();
    /// <summary>
    /// 显示标签。
    /// </summary>
    [JsonProperty("label")] public string Label { get; set; } = "";
    /// <summary>
    /// 是否使用固定文本。
    /// </summary>
    [JsonProperty("isLiteral")] public bool IsLiteral { get; set; }
    /// <summary>
    /// 文本内容。
    /// </summary>
    [JsonProperty("text")] public string Text { get; set; } = "";
}
public sealed class CsvColumnOverride
{
    /// <summary>
    /// 列标题。
    /// </summary>
    [JsonProperty("header", NullValueHandling = NullValueHandling.Ignore)] public string? Header { get; set; }
    /// <summary>
    /// 值的输出格式。
    /// </summary>
    [JsonProperty("format", NullValueHandling = NullValueHandling.Ignore)] public string? Format { get; set; }
}
public sealed class CsvNote
{
    /// <summary>
    /// 显示标签。
    /// </summary>
    [JsonProperty("label")] public string Label { get; set; } = "";
    /// <summary>
    /// 当前值。
    /// </summary>
    [JsonProperty("value")] public string Value { get; set; } = "";
}
