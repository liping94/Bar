using System.Globalization;
using System.IO;
using System.Reflection;
using BarChip.Common.Models;
using BarChip.View.Services;
using FileOperation.Csv;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BarChip.View.Models;

/// <summary>
/// 保存 CSV 模板的共用指标、工位例外、测量点选择和表头覆盖。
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
    [JsonProperty("version")] public int Version { get; set; } = 2;
    /// <summary>
    /// 名称。
    /// </summary>
    [JsonProperty("name")] public string Name { get; set; } = "多工位测试报告";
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
    [JsonProperty("metrics")] public List<string> Metrics { get; set; } = ["CenterWavelength"];
    /// <summary>
    /// 模板编制时的工位和测量点快照。
    /// </summary>
    [JsonProperty("stationSnapshots")] public List<CsvStationSnapshot> StationSnapshots { get; set; } = [];
    /// <summary>
    /// 各工位对共用指标的增删规则。
    /// </summary>
    [JsonProperty("stationRules")] public Dictionary<string, CsvStationRule> StationRules { get; set; } = [];
    /// <summary>
    /// 各工位选中的光谱点标识。
    /// </summary>
    [JsonProperty("pointSelections")] public Dictionary<string, List<string>> PointSelections { get; set; } = [];
    /// <summary>
    /// 排除输出的列键集合。
    /// </summary>
    [JsonProperty("excludedColumns")] public List<string> ExcludedColumns { get; set; } = [];
    /// <summary>
    /// 各工位内部的列顺序。
    /// </summary>
    [JsonProperty("orders")] public Dictionary<string, List<string>> Orders { get; set; } = [];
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

    public static readonly CsvMetric[] AllMetrics = [.. ReadMetrics<ResultItem>(), .. ReadMetrics<OsaPoint>(point: true)];

    /// <summary>
    /// 从可导出的结果属性中读取指标名称和单位。
    /// </summary>
    /// <param name="point">测量点。</param>
    /// <returns>允许输出的结果指标集合。</returns>
    private static IEnumerable<CsvMetric> ReadMetrics<T>(bool point = false)
    {
        foreach (var property in typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public).OrderBy(p => p.MetadataToken))
        {
            // 导出名称必须显式声明；属性原名仅用于稳定取值绑定。
            if (property.GetCustomAttribute<ExportNameAttribute>() is not { } export) continue;
            var description = property.GetCustomAttribute<GradeAttribute>()?.DisplayName ?? export.Name;
            var separator = description.IndexOf(" / ", StringComparison.Ordinal);
            yield return new(property.Name, separator < 0 ? description : description[..separator], export.Name,
                separator < 0 ? "" : description[(separator + 3)..], point);
        }
    }
    public static readonly string[] Formats = ["raw", "0", "1", "2", "3", "4", "5", "6", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "O"];
    public static readonly Dictionary<string, string> StandardFields = new()
    { ["ChipNumber"] = "Chip 编号", ["SlotNumber"] = "孔位", ["BarId"] = "Bar 编号", ["Batch"] = "批次",
        ["Product"] = "产品型号", ["Wafer"] = "晶圆", ["Tester"] = "测试人员", ["TestStartTime"] = "测试时间" };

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
    /// <returns>包含名称、稳定标识和光谱点的工位快照集合。</returns>
    public static List<CsvStationSnapshot> Conditions(CsvTemplateCatalog catalog) => catalog.Stations.Select(s => new CsvStationSnapshot
    {
        StationId = s.Key, Name = s.Label, Code = string.IsNullOrWhiteSpace(s.Prefix) ? s.Label : s.Prefix,
        SpectralPoints = s.Groups.Where(g => g.Key.Length > 0).Select(g => new CsvPointSnapshot
        { PointId = g.Key, Name = g.Label, Value = g.Value, IsPower = g.Unit == "mW", IthEnabled = g.Ith }).ToList()
    }).ToList();
    /// <summary>
    /// 将模板编辑定义序列化为 JSON。
    /// </summary>
    /// <returns>当前模板编辑定义的 JSON 文本。</returns>
    public JObject Json() => JObject.FromObject(this);
    /// <summary>
    /// 解析并验证导入的 CSV 分组编辑定义。
    /// </summary>
    /// <param name="json">JSON 配置内容。</param>
    /// <returns>从 JSON 还原并验证的模板编辑定义。</returns>
    public static CsvTemplateDefinition Parse(JObject json)
    {
        // 兼容旧模板；测试条件现在统一包含单位，不再保存独立的单位开关。
        if (json.Property("conditionUnits") is not null)
        {
            json = (JObject)json.DeepClone();
            json.Remove("conditionUnits");
        }
        var value = json.ToObject<CsvTemplateDefinition>(JsonSerializer.Create(new() { TypeNameHandling = TypeNameHandling.None,
            ObjectCreationHandling = ObjectCreationHandling.Replace, MissingMemberHandling = MissingMemberHandling.Error, MaxDepth = 32 })) ?? throw new InvalidDataException("模板为空。");
        value.Validate(); return value;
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
    { Require(values is not null && values.Distinct().Count() == values.Count && values.All(allowed.Contains), "模板含重复或不存在的选择。"); }
    /// <summary>
    /// 检查模板身份、字段来源、工位点位、列顺序和格式约束。
    /// </summary>
    public void Validate()
    {
        Require(Kind == "bar-csv-resultitem-template" && Version == 2, "请选择新方案的版本 2 模板。");
        Require(ArrayStartIndex >= 0, "数组起始索引必须是非负整数。");
        Require(Text(Name, 80, true) && Formats.Take(8).Contains(Decimals) && new[] { "code", "label", "suffix" }.Contains(Naming)
            && new[] { ",", ";", "\t" }.Contains(Delimiter), "模板名称或文件设置无效。");
        Require(PublicFields is { Count: <= 60 } && Notes is { Count: <= 40 } && StationSnapshots is { Count: <= 128 }
            && StationRules is not null && PointSelections is not null && Orders is not null && Overrides is not null, "模板结构无效。");
        foreach (var f in PublicFields)
            Require(f is not null && f.Id.StartsWith("custom-") && Guid.TryParse(f.Id[7..], out _) && Text(f.Label, 80)
                && (f.IsLiteral ? Text(f.Text, 2000, true) : Path(f.Path) && Path(f.SourceId) && !f.SourceId.Contains('.')), "公共字段定义无效。");
        Require(PublicFields.Select(f => f.Id).Distinct().Count() == PublicFields.Count, "公共字段 ID 重复。");
        foreach (var s in StationSnapshots)
        {
            Require(s is not null && Guid.TryParse(s.StationId, out _) && Text(s.Code, 80) && Text(s.Name, 120)
                && s.SpectralPoints is { Count: <= 256 }, "工位配置无效。");
            foreach (var p in s.SpectralPoints) Require(p is not null && Guid.TryParse(p.PointId, out _) && Text(p.Name, 180, true) && double.IsFinite(p.Value), "光谱点无效。");
            Require(s.SpectralPoints.Select(p => p.PointId).Distinct().Count() == s.SpectralPoints.Count, "光谱点身份重复。");
        }
        var stationIds = StationSnapshots.Select(s => s.StationId).ToArray();
        Require(stationIds.Distinct().Count() == stationIds.Length, "工位身份重复。");
        var metricIds = AllMetrics.Select(m => m.Id).ToArray(); var fields = StandardFields.Keys.Concat(PublicFields.Select(f => f.Id)).ToArray();
        Selection(Stations, stationIds); Selection(Metrics, metricIds); Selection(Common, fields);
        Selection(FileFields, fields.Except(new[] { "ChipNumber", "SlotNumber" }));
        foreach (var id in FileFields)
        {
            var field = PublicFields.FirstOrDefault(f => f.Id == id);
            Require(field?.PerChip != true && field?.SourceId != "chip", "Chip 字段只能放在数据行。");
        }
        foreach (var (id, rule) in StationRules)
        { Require(stationIds.Contains(id) && rule is not null, "工位规则无效。"); Selection(rule.Include, metricIds); Selection(rule.Exclude, metricIds); Require(!rule.Include.Intersect(rule.Exclude).Any(), "工位指标规则冲突。"); }
        foreach (var (id, points) in PointSelections)
        { Require(stationIds.Contains(id), "光谱点选择引用未知工位。"); Selection(points, StationSnapshots.Single(s => s.StationId == id).SpectralPoints.Select(p => p.PointId)); }
        var keys = StationSnapshots.SelectMany(s => AllMetrics.SelectMany(m => m.Point
            ? s.SpectralPoints.Select(p => Key(s.StationId, p.PointId, m.Id)) : new[] { Key(s.StationId, null, m.Id) })).ToArray();
        Selection(ExcludedColumns, keys);
        Selection(ColumnOrder, keys.Concat(fields.Select(f => "common|" + f)));
        foreach (var (id, order) in Orders) { Require(stationIds.Contains(id), "工位排序无效。"); Selection(order, keys.Where(k => k.StartsWith(id + "|"))); }
        foreach (var (key, item) in Overrides)
            Require((keys.Contains(key) || fields.Any(f => key == "common|" + f)) && item is not null
                && (item.Header is null || Text(item.Header, 150, true)) && (item.Format is null || Formats.Contains(item.Format)), "单列名称或格式无效。");
        foreach (var note in Notes) Require(note is not null && Text(note.Label, 200) && Text(note.Value, 500, true), "说明行无效。");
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
        var chip = custom?.PerChip == true || custom?.SourceId == "chip" || custom is null && id is "ChipNumber" or "SlotNumber";
        var path = custom is null ? id : custom.SourceId is "document" or "chip" ? custom.Path : custom.SourceId + "." + custom.Path;
        return (custom?.Label ?? StandardFields[id], new() { Source = chip ? CsvValueSource.Common : CsvValueSource.Document, Path = path });
    }
    /// <summary>
    /// 将编辑器的格式选项转换为 .NET 数值格式字符串。
    /// </summary>
    /// <param name="format">值的输出格式。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(string? format) => format is null or "raw" ? "" : int.TryParse(format, out _) ? "F" + format : format;
    /// <summary>
    /// 将公共字段、共用指标及工位例外展开为最终 CSV 输出模板。
    /// </summary>
    /// <returns>经过验证的完整 CSV 文件模板。</returns>
    public CsvDocumentTemplate Compile() => Compile(out _);
    /// <summary>
    /// 将公共字段、共用指标及工位例外展开为最终 CSV 输出模板。
    /// </summary>
    /// <param name="columnKeys">当前列键集合。</param>
    /// <returns>经过验证的完整 CSV 文件模板。</returns>
    public CsvDocumentTemplate Compile(out IReadOnlyList<string> columnKeys)
    {
        Validate(); var template = new CsvDocumentTemplate { SplitChar = Delimiter, Designer = Json() };
        var entriesByKey = new Dictionary<string, CsvDocumentColumn>();
        foreach (var id in FileFields) { var field = Public(id); template.PreambleRows.Add([new() { Text = field.Label }, field.Binding]); }
        foreach (var note in Notes) template.PreambleRows.Add(note.Value.Length == 0 ? [new() { Text = note.Label }] : [new() { Text = note.Label }, new() { Text = note.Value }]);
        if (Blank) template.PreambleRows.Add([]);
        foreach (var id in Common)
        {
            var field = Public(id); Overrides.TryGetValue("common|" + id, out var edit); field.Binding.Format = Format(edit?.Format);
            entriesByKey.Add("common|" + id, new() { Header = edit?.Header ?? field.Label, Value = field.Binding });
        }
        foreach (var id in Stations)
        {
            var station = StationSnapshots.Single(s => s.StationId == id); StationRules.TryGetValue(id, out var rule);
            var metrics = AllMetrics.Where(m => (Metrics.Contains(m.Id) || rule?.Include.Contains(m.Id) == true) && rule?.Exclude.Contains(m.Id) != true).ToArray();
            var points = station.SpectralPoints.Where(p => !PointSelections.TryGetValue(id, out var selected) || selected.Contains(p.PointId));
            var entries = metrics.Where(m => !m.Point).Select(m => (Metric: m, Point: (CsvPointSnapshot?)null))
                .Concat(points.SelectMany(p => metrics.Where(m => m.Point).Select(m => (Metric: m, Point: (CsvPointSnapshot?)p)))).ToArray();
            var columns = new Dictionary<string, CsvDocumentColumn>();
            foreach (var (metric, point) in entries)
            {
                var key = Key(id, point?.PointId, metric.Id); if (ExcludedColumns.Contains(key)) continue;
                Overrides.TryGetValue(key, out var edit);
                var condition = point is null || !ShowCondition ? "" : point.Label();
                var name = Naming == "label" ? metric.Label : metric.ExportName;
                // 起始索引只影响表头编号；筛选点位、移动列或结果数组乱序不改变点位编号。
                if (point is not null) name += ((long)ArrayStartIndex + station.SpectralPoints.IndexOf(point)).ToString(CultureInfo.InvariantCulture);
                var stationCode = UseStationPrefix ? station.Code : "";
                var parts = Naming == "suffix" ? new[] { name, condition, stationCode } : new[] { stationCode, name, condition };
                columns.Add(key, new() { Header = edit?.Header ?? string.Join("_", parts.Where(p => p.Length > 0)), Value = new()
                { Source = CsvValueSource.Test, TestKey = id, Path = point is null ? "Result." + metric.Id : metric.Id,
                    CollectionPath = point is null ? "" : "Result.OsaPoints", ItemKey = point?.PointId ?? "", Format = Format(edit?.Format ?? Decimals) } });
            }
            var order = Orders.GetValueOrDefault(id) ?? [];
            foreach (var key in order.Where(columns.ContainsKey).Concat(columns.Keys.Where(k => !order.Contains(k)))) entriesByKey.Add(key, columns[key]);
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
        if (ColumnOrder.Count == 0) return defaults;
        var order = ColumnOrder.ToList(); var known = order.ToHashSet();
        // 新勾选的列靠近其默认相邻列；已有列和暂时取消勾选的列保留保存的位置。
        for (var i = 0; i < defaults.Count; i++)
        {
            var key = defaults[i]; if (!known.Add(key)) continue;
            if (i > 0) order.Insert(order.IndexOf(defaults[i - 1]) + 1, key);
            else { var next = defaults.Skip(1).FirstOrDefault(known.Contains); order.Insert(next is null ? order.Count : order.IndexOf(next), key); }
        }
        var active = defaults.ToHashSet(); return order.Where(active.Contains).ToArray();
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
        Compile(out var keys); var order = keys.ToList();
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
        if (string.IsNullOrWhiteSpace(Name)) return "请填写模板名称。";
        foreach (var id in Stations)
        {
            var live = Conditions(catalog).FirstOrDefault(s => s.StationId == id); var saved = StationSnapshots.Single(s => s.StationId == id);
            if (live is null) return saved.Code + " 工位不存在，请取消选择并重新选择当前型号的工位。";
            if (live.Signature != saved.Signature) return saved.Code + " 的测试条件已变化，请同步测试条件。";
        }
        var template = Compile();
        foreach (var b in template.PreambleRows.SelectMany(r => r).Concat(template.Columns.Select(c => c.Value)).Where(b => b.Source is CsvValueSource.Document or CsvValueSource.Common))
            if (!catalog.PublicFields.Any(f => f.Source == b.Source && f.Path == b.Path)) return "公共来源不存在，请重新选择：" + b.Path;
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
        StationRules = StationRules.ToDictionary(k => Id(k.Key), k => k.Value); PointSelections = PointSelections.ToDictionary(k => Id(k.Key), k => k.Value);
        Orders = Orders.ToDictionary(k => Id(k.Key), k => k.Value.Select(Column).ToList());
        ColumnOrder = ColumnOrder.Select(Column).ToList();
        Overrides = Overrides.ToDictionary(k => Column(k.Key), k => k.Value); ExcludedColumns = ExcludedColumns.Select(Column).ToList();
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
public sealed record CsvMetric(string Id, string Label, string ExportName, string Unit, bool Point = false)
{
    /// <summary>
    /// 当前选择标签。
    /// </summary>
    public string SelectionLabel => $"{Label}（{ExportName}）";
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
    /// 光谱测量点集合。
    /// </summary>
    public List<CsvPointSnapshot> SpectralPoints { get; set; } = [];
    // 配置点的顺序决定表头索引，配置重排后也需要同步；取值依然使用 PointId。
    /// <summary>
    /// 用于比较内容是否变化的签名。
    /// </summary>
    [JsonIgnore] public string Signature => JsonConvert.SerializeObject(new { Code, Name, Points = SpectralPoints.Select(p => new { p.PointId, p.Value, p.IsPower, p.IthEnabled }) });
}
public sealed class CsvPointSnapshot
{
    /// <summary>
    /// 测量点的稳定标识。
    /// </summary>
    public string PointId { get; set; } = "";
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set; } = "";
    /// <summary>
    /// 当前值。
    /// </summary>
    public double Value { get; set; }
    /// <summary>
    /// 是否功率。
    /// </summary>
    public bool IsPower { get; set; }
    /// <summary>
    /// 是否启用阈值电流计算。
    /// </summary>
    public bool IthEnabled { get; set; }
    /// <summary>
    /// 生成列或测量点的显示标签。
    /// </summary>
    /// <returns>包含测量条件的列标签。</returns>
    public string Label() => (IthEnabled ? "ITH" + (Value >= 0 ? "+" : "") : "") + Value.ToString("G", CultureInfo.InvariantCulture) + (IsPower ? "mW" : "mA");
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
    /// 公共字段所引用的已登记来源标识。
    /// </summary>
    [JsonProperty("sourceId")] public string SourceId { get; set; } = "document";
    /// <summary>
    /// 属性访问路径。
    /// </summary>
    [JsonProperty("path")] public string Path { get; set; } = "";
    /// <summary>
    /// 是否使用固定文本。
    /// </summary>
    [JsonProperty("isLiteral")] public bool IsLiteral { get; set; }
    /// <summary>
    /// 是否从当前芯片行取值。
    /// </summary>
    [JsonProperty("perChip")] public bool PerChip { get; set; }
    /// <summary>
    /// 文本内容。
    /// </summary>
    [JsonProperty("text")] public string Text { get; set; } = "";
}
public sealed class CsvStationRule
{
    /// <summary>
    /// 额外包含的指标键。
    /// </summary>
    [JsonProperty("include")] public List<string> Include { get; set; } = [];
    /// <summary>
    /// 需要排除的指标键。
    /// </summary>
    [JsonProperty("exclude")] public List<string> Exclude { get; set; } = [];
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
