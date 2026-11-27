namespace BarChip.Common.Models.Csv;

/// <summary>
/// 一根 Bar 的文件公共信息。业务入口负责赋值，模板只选择属性，不查首页或全局对象。
/// 人员、批次和测试时间应使用测试时保存的记录；导出时间在导出时填写。
/// </summary>
public sealed record CsvFileInfo
{
    [CsvTemplateField("UiBarID", Id = "BarId")] public string? BarId { get; init; }
    [CsvTemplateField("UiBarName", Id = "BarName")] public string? BarName { get; init; }
    [CsvTemplateField("UiProductModel", Id = "Product")] public string? Product { get; init; }
    [CsvTemplateField("UiBatch", Id = "Batch")] public string? Batch { get; init; }
    [CsvTemplateField("UiWafer", Id = "Wafer")] public string? Wafer { get; init; }
    [CsvTemplateField("UiTester", Id = "Tester")] public string? Tester { get; init; }
    [CsvTemplateField("UiTestTime", Id = "TestStartTime")] public DateTimeOffset? TestStartTime { get; init; }
    [CsvTemplateField("UiTestCompletionTime", Id = "TestEndTime")] public DateTimeOffset? TestEndTime { get; init; }
    [CsvTemplateField("UiExportTime", Id = "ExportTime")] public DateTimeOffset? ExportTime { get; init; }
    [CsvTemplateField("UiCurrentModel", Id = "ModelName")] public string? ModelName { get; init; }
    [CsvTemplateField("UiModelCode", Id = "ModelCode")] public string? ModelCode { get; init; }
    [CsvTemplateField("UiSoftwareVersion", Id = "SoftwareVersion")] public string? SoftwareVersion { get; init; }
}
