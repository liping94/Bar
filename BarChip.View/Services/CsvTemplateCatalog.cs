using BarChip.Common.Models;
using BarChip.View.Conditions;
using FileOperation.Csv;

namespace BarChip.View.Services;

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
public sealed record CsvTemplateStation(string Key, string Label, string Prefix, IReadOnlyList<CsvTemplateGroup> Groups);

/// <summary>
/// 提供模板可选项及明确标注的示例记录，不读取生产历史或设备。
/// </summary>
public sealed class CsvTemplateCatalog
{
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
    private readonly IReadOnlyList<CsvAggregateRecord> _samples;
    /// <summary>
    /// 初始化 CsvTemplateCatalog 实例。
    /// </summary>
    /// <param name="condition">测试条件。</param>
    /// <param name="sources">数据来源集合。</param>
    public CsvTemplateCatalog(ProcessCondition? condition, CsvPublicSources? sources = null)
    {
        sources ??= new(); var publicData = sources.Capture(SampleFile());
        DocumentSample = publicData.Values;
        Stations = (condition?.StationConditions ?? []).Select(station => new CsvTemplateStation(station.Id.ToString("D"),
            station.Info?.Description ?? BarChip.Language.LangService.Instance.GetValue("CsvTemplateStation"), station.Info?.Prefix ?? "",
            PointSourceCatalogue.Describe(station.GetType()).SelectMany(source =>
                PointSourceCatalogue.Points(station, source).Select((point, index) => new CsvTemplateGroup(
                    source.Id, point.PointId.ToString("D"), point.Name ?? BarChip.Language.LangService.Instance.Format("UiPoint0", index + 1), point.Describe()))).ToArray())).ToArray();
        _samples = sources.CaptureRows(CreateSampleRecords(), out var rowFields);
        PublicFields = publicData.Fields.Concat(rowFields).ToArray();
    }

    /// <summary>
    /// 创建示例导出所需的文件公共信息。
    /// </summary>
    /// <returns>模板示例使用的文件级公共信息。</returns>
    public static CsvFileInfo SampleFile() => new()
    {
        BarId = "BAR001", BarName = BarChip.Language.LangService.Instance.GetValue("UiSampleBar"), Product = "SAMPLE-01", Batch = "B20261026", Wafer = "W001", Tester = BarChip.Language.LangService.Instance.GetValue("UiSampleTester"),
        TestStartTime = new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.FromHours(8)),
        TestEndTime = new DateTimeOffset(2026, 10, 26, 9, 5, 0, TimeSpan.FromHours(8)),
        ExportTime = new DateTimeOffset(2026, 10, 26, 9, 10, 0, TimeSpan.FromHours(8))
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
    private IReadOnlyList<CsvAggregateRecord> CreateSampleRecords() => Enumerable.Range(1, 3).Select(chip =>
        new CsvAggregateRecord(new { BarId = "BAR001", ChipNumber = chip, SlotNumber = 1 },
            Stations.Select((station, index) => (object)new
            {
                StationId = Guid.Parse(station.Key),
                Result = SampleResult(station, chip, index)
            }))).ToArray();

    /// <summary>按元数据生成预览示例；新增集合无需编写样例分支。</summary>
    private static ResultItem SampleResult(CsvTemplateStation station, int chip, int stationIndex)
    {
        var result = new ResultItem();
        foreach (var member in GradeMetadata.Describe(typeof(ResultItem)).Where(m => m.Collection is null))
            SetSample(result, member, chip + stationIndex + 0.1);
        foreach (var collection in GradeMetadata.Collections(typeof(ResultItem)))
        {
            var items = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(collection.ElementType))!;
            foreach (var point in station.Groups.Where(g => g.SourceId == collection.SourceId))
            {
                var item = (ResultPointBase)Activator.CreateInstance(collection.ElementType)!;
                item.PointId = Guid.Parse(point.Key);
                foreach (var member in GradeMetadata.Describe(typeof(ResultItem)).Where(m => m.Collection == collection))
                    SetSample(item, member, chip + stationIndex + items.Count + 0.1);
                items.Add(item);
            }
            collection.Write(result, items);
        }
        return result;
    }

    private static void SetSample(object owner, GradeMember member, double value)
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
        if (leaf.SetMethod?.IsPublic == true)
            leaf.SetValue(owner, Convert.ChangeType(value, Nullable.GetUnderlyingType(leaf.PropertyType) ?? leaf.PropertyType, System.Globalization.CultureInfo.InvariantCulture));
    }

}
