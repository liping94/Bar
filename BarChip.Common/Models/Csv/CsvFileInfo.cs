namespace BarChip.Common.Models.Csv;

/// <summary>
/// 一根 Bar 的文件公共信息。业务入口负责赋值，模板只选择属性，不查首页或全局对象。
/// 人员、批次和测试时间应使用测试时保存的记录；导出时间在导出时填写。
/// </summary>
public sealed record CsvFileInfo
{
    [CsvField("UiBarID", basic: true)] public string? BarId { get; init; }
    [CsvField("UiBarName")] public string? BarName { get; init; }
    [CsvField("UiProductModel", basic: true)] public string? Product { get; init; }
    [CsvField("UiBatch", basic: true)] public string? Batch { get; init; }
    [CsvField("UiWafer", basic: true)] public string? Wafer { get; init; }
    [CsvField("UiTester", basic: true)] public string? Tester { get; init; }
    [CsvField("UiTestTime", basic: true)] public DateTimeOffset? TestStartTime { get; init; }
    [CsvField("UiTestCompletionTime")] public DateTimeOffset? TestEndTime { get; init; }
    [CsvField("UiExportTime")] public DateTimeOffset? ExportTime { get; init; }
    [CsvField("UiCurrentModel", "system")] public string? ModelName { get; init; }
    [CsvField("UiModelCode", "system")] public string? ModelCode { get; init; }
    [CsvField("UiSoftwareVersion", "system")] public string? SoftwareVersion { get; init; }
}
