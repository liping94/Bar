using BarChip.Common.Models;
using BarChip.View.Conditions;
using FileOperation.Csv;

namespace BarChip.View.Services;

/// <summary>
/// 模板条件分组及其显示值。
/// </summary>
/// <param name="Key">用于查找或绑定的键。</param>
/// <param name="Label">显示标签。</param>
/// <param name="Value">当前值。</param>
/// <param name="Unit">数值单位。</param>
/// <param name="Ith">是否使用阈值电流条件。</param>
public sealed record CsvTemplateGroup(string Key, string Label, double Value, string Unit, bool Ith);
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
            station.Info?.Description ?? "工位", station.Info?.Prefix ?? "",
            OperationExecutionService.SpectralPoints(station).Select(point => new CsvTemplateGroup(point.PointId.ToString("D"),
                point.Name, point.Value, point.IsPower ? "mW" : "mA", point.IthEnabled)).ToArray())).ToArray();
        _samples = sources.CaptureRows(CreateSampleRecords(), out var rowFields);
        PublicFields = publicData.Fields.Concat(rowFields).ToArray();
    }

    /// <summary>
    /// 创建示例导出所需的文件公共信息。
    /// </summary>
    /// <returns>模板示例使用的文件级公共信息。</returns>
    public static CsvFileInfo SampleFile() => new()
    {
        BarId = "BAR001", BarName = "示例 Bar", Product = "SAMPLE-01", Batch = "B20261026", Wafer = "W001", Tester = "示例人员",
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
                Result = new ResultItem
                {
                    Ith = 12 + chip * .1 + index * .2, Iop = 100 + chip, Vop = 1.8 + chip * .01 + index * .02,
                    Pout = 10 + chip + index, PeakWavelength = 1550 + chip * .01, SlopeEfficiency = .5 + chip * .01,
                    SpectralWidth = .1 + chip * .001, SeriesResistance = 2 + chip * .1,
                    OsaPoints = station.Groups.Where(g => g.Key.Length > 0).Select((g, p) => new OsaPoint
                    {
                        PointId = Guid.Parse(g.Key), CenterWavelength = 1550 + index + chip * .01 + p * .1,
                        PeakPower = -10 + chip * .1 + p, SmSr = 40 + chip + p
                    }).ToArray()
                }
            }))).ToArray();

}
