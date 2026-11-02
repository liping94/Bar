namespace BarChip.Common.Models.Csv;

/// <summary>一颗 Chip 的公共信息及各工位结果；工位结果允许按任意顺序提供。</summary>
public sealed record CsvChipRecord(CsvChipInfo Chip, IReadOnlyList<CsvStationResult> TestResults);
