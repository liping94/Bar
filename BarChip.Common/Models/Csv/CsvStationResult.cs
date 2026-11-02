namespace BarChip.Common.Models.Csv;

/// <summary>一个工位的真实结果；按稳定工位身份匹配，不使用报告表头匹配。</summary>
public sealed record CsvStationResult(Guid StationId, ResultItem Result);
