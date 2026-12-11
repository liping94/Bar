namespace BarChip.Common.Models.Csv;

/// <summary>
/// 一根 Bar 的文件公共信息。业务入口负责赋值，模板只选择属性，不查首页或全局对象。
/// 人员、批次和测试时间应使用测试时保存的记录；导出时间在导出时填写。
/// </summary>
public sealed record CsvFileInfo
{
    [DataField("UiBarID")] public string? BarId { get; init; }
    [DataField("UiBarName")] public string? BarName { get; init; }
    [DataField("UiProductModel")] public string? Product { get; init; }
    [DataField("UiBatch")] public string? Batch { get; init; }
    [DataField("UiWafer")] public string? Wafer { get; init; }
    [DataField("UiTester")] public string? Tester { get; init; }
    [DataField("UiTestTime")] public DateTimeOffset? TestStartTime { get; init; }
    [DataField("UiTestCompletionTime")] public DateTimeOffset? TestEndTime { get; init; }
    [DataField("UiExportTime")] public DateTimeOffset? ExportTime { get; init; }
    [DataField("UiCurrentModel")] public string? ModelName { get; init; }
    [DataField("UiModelCode")] public string? ModelCode { get; init; }
    [DataField("UiSoftwareVersion")] public string? SoftwareVersion { get; init; }
}
