using System.Globalization;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Common.Models.Csv;
using BarChip.Flow.Export;
using BarChip.Language;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services.Evaluation;
using FileOperation.Csv;
using Newtonsoft.Json.Linq;

namespace BarChip.View.Services.Csv;

/// <summary>
/// 模板条件分组及其显示值。
/// </summary>
/// <param name="Key">用于查找或绑定的键。</param>
/// <param name="Label">显示标签。</param>
/// <param name="SourceId">测量点的来源标识。</param>
/// <param name="ConditionLabel">条件类型生成的显示说明。</param>
public sealed record CsvTemplateGroup(string SourceId, string Key, string Label, string ConditionLabel);
/// <summary>
/// 模板中的工位及条件分组。
/// </summary>
/// <param name="Key">用于查找或绑定的键。</param>
/// <param name="Label">显示标签。</param>
/// <param name="Prefix">名称前缀。</param>
/// <param name="Groups">分组集合。</param>
public sealed record CsvTemplateStation(string Key, string Label, string Prefix, IReadOnlyList<CsvTemplateGroup> Groups)
{
    public IReadOnlyList<CsvTemplateCondition> Conditions { get; init; } = [];
    public bool Participates { get; init; } = true;
}

/// <summary>
/// 提供模板可选项及明确标注的示例记录，不读取生产历史或设备。
/// </summary>
public sealed class CsvTemplateCatalog
{
    public const int SampleRoundCount = 3;
    private readonly ProcessCondition? _condition;
    /// <summary>
    /// 可复用的公共字段定义。
    /// </summary>
    public IReadOnlyList<CsvPublicField> PublicFields { get; }
    /// <summary>
    /// 文件级公共信息示例。
    /// </summary>
    public object DocumentSample { get; }
    /// <summary>
    /// 工位集合。
    /// </summary>
    public IReadOnlyList<CsvTemplateStation> Stations { get; }
    public IReadOnlyList<CsvTemplateStation> SampleStations { get; }
    public CsvFileInfo SampleInfo { get; }
    public IReadOnlyList<CsvChipRecord> SampleChipRecords { get; }
    private readonly IReadOnlyList<CsvAggregateRecord> _samples;
    /// <summary>
    /// 初始化 CsvTemplateCatalog 实例。
    /// </summary>
    /// <param name="condition">测试条件。</param>
    public CsvTemplateCatalog(ProcessCondition? condition, IEnumerable<StationCondition>? enabledStations = null)
        : this(condition, 0, (enabledStations ?? condition?.EnabledStations ?? []).Select(station => station.Id).ToHashSet()) { }

    private readonly IReadOnlySet<Guid> _enabled;
    internal bool IsStationAvailable(string? id) => id is null || Guid.TryParse(id, out var key) && _enabled.Contains(key);

    private CsvTemplateCatalog(ProcessCondition? condition, int sampleRound, IReadOnlySet<Guid> enabled)
    {
        _condition = condition;
        _enabled = enabled;
        var configured = condition?.StationConditions.ToArray() ?? [];
        var firstEnabled = configured.FirstOrDefault(station => enabled.Contains(station.Id))?.Id;
        var fixedPoint = configured.Where(station => enabled.Contains(station.Id)).SelectMany(s => s.SpectralCondition?.ConditionItems.OfType<SpectralPointCondition>() ?? [])
            .FirstOrDefault(point => point.AddFunItem?.AddMode == FuncAddMode.SpecifiedCur && !point.UsesIth);
        Stations = configured.Select(station => DescribeStation(station,
            enabled.Contains(station.Id) && (sampleRound != 2 || station.Id == firstEnabled),
            sampleRound == 0 ? null : fixedPoint)).ToArray();
        SampleStations = Stations.Where(station => station.Participates).ToArray();
        SampleInfo = SampleFile(sampleRound);
        SampleChipRecords = CreateSampleRecords(sampleRound);
        var data = new CsvReportData(SampleInfo, SampleChipRecords);
        DocumentSample = data.Document;
        _samples = data.Rows;
        PublicFields = CsvPublicFieldCatalog.Fields;
    }

    public CsvTemplateCatalog ForSampleRound(int round) => round == 0 ? this : new(_condition, round, _enabled);

    /// <summary>正式导出从任务启动时捕获的设置取值，独立工位未参与时保留字段身份及表头。</summary>
    internal static IReadOnlyList<CsvTemplateStation> DescribeStations(ProcessCondition condition, IReadOnlySet<Guid> participatingStations) =>
        condition.StationConditions.Select(station => DescribeStation(station, participatingStations.Contains(station.Id), null)).ToArray();

    private static CsvTemplateStation DescribeStation(StationCondition station, bool participates, SpectralPointCondition? sampleFixedPoint)
    {
        var groups = new List<CsvTemplateGroup>();
        var conditions = new List<CsvTemplateCondition>();
        var lang = LangService.Instance;

        void Add(string key, string label, string header, string path, string unit, object? value, Type valueType)
        {
            if (value is Enum or char) value = value.ToString();
            conditions.Add(new(key, label, path, unit, participates && value is not null ? new JValue(value) : null,
                ResultMetadata.IsNumber(valueType) ? 1 : null) { DefaultHeader = header });
        }

        foreach (var field in CsvTemplateConditionMetadata.StationFields)
        {
            if (!field.TryRead(station, out var value)) continue;
            Add("scalar|" + field.Key, lang.TranslateDisplay(field.DisplayName), lang.TranslateDisplay(field.Name),
                field.Path, field.Unit, value, field.ValueType);
        }

        void AddCondition(object condition, string locator, string title)
        {
            foreach (var field in CsvTemplateConditionMetadata.ConditionFields(condition.GetType()))
            {
                if (!field.TryRead(condition, out var value)) continue;
                var label = field.Access[0].Name switch
                {
                    nameof(LivCondition.EaBias) => $"{title} · {lang.GetValue("SoaEaBias")}",
                    nameof(LivCondition.SoaBias) => $"{title} · {lang.GetValue("TestSoaBias")}",
                    _ => title
                };
                Add($"{locator}|{field.Key}", $"{label} · {lang.TranslateDisplay(field.DisplayName)}",
                    $"{label} · {lang.TranslateDisplay(field.Name)}", $"{locator}.{field.Path}", field.Unit, value, field.ValueType);
            }
        }

        // 先定位条件序号，再使用测点标识定位该组内的点。
        void AddConditionPoint(string locator, string pointPath, PointConditionBase point, string label)
        {
            foreach (var field in CsvTemplateConditionMetadata.PointFields(point.GetType()))
            {
                if (point is EaPointCondition eaPoint && !eaPoint.HasCsvField(field.Path)) continue;
                if (!field.TryRead(point, out var value)) continue;
                var (name, displayName, unit) = point.DescribeCsvField(field);
                Add($"{locator}|{pointPath}[{point.PointId:D}].{field.Key}",
                    $"{label} · {lang.TranslateDisplay(displayName)}", $"{label} · {lang.TranslateDisplay(name)}",
                    $"{locator}.{pointPath}[{point.PointId:D}].{field.Path}", unit, value, field.ValueType);
            }
        }

        foreach (var (liv, index) in station.LivConditions.Select((item, position) => (item, position + 1)))
        {
            var locator = $"{nameof(station.LivConditions)}[{index}]";
            var title = $"LIV {index}";
            AddCondition(liv, locator, title);
            // Vf 的条件和结果已经共用已发布的点来源，保留原列身份。
            foreach (var group in (liv.Metering.Items ?? []).Where(group => group.Type != DataType.Vf))
            foreach (var (point, position) in group.ConditionItems.OrderBy(point => point.Index).Select((point, position) => (point, position)))
            {
                var name = string.IsNullOrWhiteSpace(point.Name) ? lang.Format("UiPoint0", position + 1) : point.Name;
                AddConditionPoint(locator, $"Metering[{group.Type}].ConditionItems", point, $"{title} · {group.Type} · {name}");
            }
        }
        foreach (var (ea, index) in station.EaConditions.Select((item, position) => (item, position + 1)))
        {
            var locator = $"{nameof(station.EaConditions)}[{index}]";
            var title = $"EA {index}";
            AddCondition(ea, locator, title);
            foreach (var point in ea.Points)
                AddConditionPoint(locator, nameof(ea.Points), point, $"{title} · {point.Name}");
        }
        foreach (var (soa, index) in station.SoaConditions.Select((item, position) => (item, position + 1)))
        {
            var locator = $"{nameof(station.SoaConditions)}[{index}]";
            var title = $"SOA {index}";
            AddCondition(soa, locator, title);
            foreach (var point in soa.Points.OrderBy(point => point.Index))
                AddConditionPoint(locator, nameof(soa.Points), point, $"{title} · {lang.Format("UiPoint0", point.Index)}");
        }

        var vfConditions = StationMeasurementCatalogue.VfConditionTitles(station);
        foreach (var source in PointSourceCatalogue.Describe(station.GetType()))
        {
            var path = source.ItemsProperty is { } items ? $"{source.Property.Name}.{items.Name}" : source.Property.Name;
            var points = PointSourceCatalogue.Points(station, source).Where(point => point is not WavelengthDifferenceRule { IsEnabled: false })
                .OrderBy(point => point is ConditionBaseItem indexed ? indexed.Index : 0);
            foreach (var (point, index) in points.Select((point, index) => (point, index)))
            {
                var pointId = point.PointId.ToString("D");
                var label = string.IsNullOrWhiteSpace(point.Name) ? lang.Format("UiPoint0", index + 1) : point.Name;
                label = StationMeasurementCatalogue.PointLabel(source.Id, point.PointId, label, vfConditions)!;
                double? sampleValue = ReferenceEquals(point, sampleFixedPoint) ? sampleFixedPoint!.Value + 20 : null;
                var conditionLabel = sampleValue is { } current
                    ? sampleFixedPoint!.DescribeValue(current) : point.Describe();
                groups.Add(new(source.Id, pointId, label, conditionLabel));

                foreach (var field in CsvTemplateConditionMetadata.PointFields(point.GetType()))
                {
                    if (!field.TryRead(point, out var value)) continue;
                    if (sampleValue is { } sample && field.Path == nameof(CustomConditionItem.Value)) value = sample;
                    var (name, displayName, unit) = point.DescribeCsvField(field);
                    Add($"{source.Id}/{pointId}|{field.Key}", $"{label} · {lang.TranslateDisplay(displayName)}",
                        $"{label} · {lang.TranslateDisplay(name)}", $"{path}[{pointId}].{field.Path}", unit, value, field.ValueType);
                }
            }
        }

        return new(station.Id.ToString("D"), station.Info?.Description ?? lang.GetValue("CsvTemplateStation"), station.Info?.Prefix ?? "", groups)
        {
            Conditions = conditions,
            Participates = participates
        };
    }

    /// <summary>
    /// 创建示例导出所需的文件公共信息。
    /// </summary>
    /// <returns>模板示例使用的文件级公共信息。</returns>
    public static CsvFileInfo SampleFile(int round = 0) => new()
    {
        BarId = round == 2 ? "S02" : "S01", BarName = LangService.Instance.GetValue("UiSampleBar"), Product = "DFB-1310", Batch = "B20261127", Wafer = "W001", Tester = LangService.Instance.GetValue("UiSampleTester"),
        TestStartTime = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(8)).AddMinutes(round * 75),
        TestEndTime = new DateTimeOffset(2026, 11, 27, 9, 5, 0, TimeSpan.FromHours(8)).AddMinutes(round * 75),
        ExportTime = new DateTimeOffset(2026, 11, 27, 9, 10, 0, TimeSpan.FromHours(8)).AddMinutes(round * 75),
        ModelName = "DFB-1310", ModelCode = "DFB-1310", SoftwareVersion = "1.0.0"
    };
    /// <summary>
    /// 创建模板预览使用的芯片示例记录。
    /// </summary>
    /// <returns>芯片公共数据与各工位结果的快照集合。</returns>
    public IReadOnlyList<CsvAggregateRecord> SampleRecords() => _samples;
    /// <summary>
    /// 生成具有工位结果和测量点的示例记录。
    /// </summary>
    /// <returns>芯片公共数据与各工位结果的快照集合。</returns>
    private IReadOnlyList<CsvChipRecord> CreateSampleRecords(int round) => Enumerable.Range(1, 3).Select(chip =>
        new CsvChipRecord(new CsvChipInfo { ChipNumber = chip, SlotNumber = round == 2 ? 2 : 1 },
            SampleStations.Select((station, index) => new CsvStationResult(Guid.Parse(station.Key),
                SampleResult(station, chip, index, round))).ToArray())).ToArray();

    /// <summary>按元数据生成预览示例；新增集合无需编写样例分支。</summary>
    private static ResultItem SampleResult(CsvTemplateStation station, int chip, int stationIndex, int round)
    {
        var result = new ResultItem();
        var members = ResultMetadata.Fields(typeof(ResultItem));
        foreach (var member in members.Where(m => m.Collection is null))
            SetSample(result, member, 16 + chip + stationIndex + round * 0.12);
        result.Passed = chip != 3;
        foreach (var collection in ResultMetadata.Collections(typeof(ResultItem)))
        {
            var items = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(collection.ElementType))!;
            var points = station.Groups.Where(g => g.SourceId == collection.SourceId).ToArray();
            foreach (var (point, index) in points.Select((point, index) => (point, index)))
            {
                if (round == 1 && chip == 2 && index == 1 && stationIndex == 0) continue;
                var item = (ResultPointBase)Activator.CreateInstance(collection.ElementType)!;
                item.PointId = Guid.Parse(point.Key);
                foreach (var member in members.Where(m => m.Collection == collection))
                    SetSample(item, member, member.MetricId == "wavelength"
                        ? 1309.7 + chip * 0.11 + stationIndex * 1.2 - index * 0.30 + round * 0.25
                        : chip + stationIndex + index + round * 0.15 + 0.1);
                items.Add(item);
            }
            // 模拟仪器写入顺序与配置顺序不同。
            if (chip == 1 && items.Count > 1)
            {
                var first = items[0];
                items.RemoveAt(0);
                items.Add(first);
            }
            collection.Write(result, items);
        }
        return result;
    }

    private static void SetSample(object owner, ResultFieldDefinition member, double value)
    {
        foreach (var property in member.Access.Take(member.Access.Count - 1))
        {
            var next = property.GetValue(owner);
            if (next is null && property.SetMethod?.IsPublic == true)
            { next = Activator.CreateInstance(property.PropertyType); property.SetValue(owner, next); }
            if (next is null) return;
            owner = next;
        }
        var leaf = member.Access[^1];
        if (leaf.SetMethod?.IsPublic != true) return;

        // 预览使用明确的示例数据；非数值字段不能按 double 转换，也不能因此阻断整个模板。
        var type = member.ValueType;
        object? sample = type == typeof(string) ? $"{member.DefaultHeader}-{(int)value}"
            : type == typeof(DateTime) ? new DateTime(2026, 11, 27, 9, 0, 0).AddMinutes((int)value)
            : type == typeof(DateTimeOffset) ? new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(8)).AddMinutes((int)value)
            : type == typeof(TimeSpan) ? TimeSpan.FromSeconds(value)
            : type == typeof(Guid) ? Guid.Parse("00000000-0000-0000-0000-000000000001")
            : type == typeof(bool) ? true
            : type == typeof(char) ? 'A'
            : type.IsEnum ? Enum.GetValues(type).GetValue(0)
            : ResultMetadata.IsNumber(type) ? Convert.ChangeType(value, type, CultureInfo.InvariantCulture)
            : null;
        if (sample is not null) leaf.SetValue(owner, sample);
    }

}
