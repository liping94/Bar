namespace BarChip.Common.Models.Csv;

/// <summary>
/// 一根 Bar 的文件公共信息。业务入口负责赋值，模板只选择属性，不查首页或全局对象。
/// 人员、批次和测试时间应使用测试时保存的记录；导出时间在导出时填写。
/// </summary>
public sealed record CsvFileInfo
{
    [DataField("BarId", "UiBarID")] public string? BarId { get; init; }
    [DataField("BarName", "UiBarName")] public string? BarName { get; init; }
    [DataField("Product", "UiProductModel")] public string? Product { get; init; }
    [DataField("Batch", "UiBatch")] public string? Batch { get; init; }
    [DataField("Wafer", "UiWafer")] public string? Wafer { get; init; }
    [DataField("Tester", "UiTester")] public string? Tester { get; init; }
    [DataField("TestStartTime", "UiTestTime")] public DateTimeOffset? TestStartTime { get; init; }
    [DataField("TestEndTime", "UiTestCompletionTime")] public DateTimeOffset? TestEndTime { get; init; }
    [DataField("ExportTime", "UiExportTime")] public DateTimeOffset? ExportTime { get; init; }
    [DataField("ModelName", "UiCurrentModel")] public string? ModelName { get; init; }
    [DataField("ModelCode", "UiModelCode")] public string? ModelCode { get; init; }
    [DataField("SoftwareVersion", "UiSoftwareVersion")] public string? SoftwareVersion { get; init; }
}
