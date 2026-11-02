namespace BarChip.Common.Models.Csv;

/// <summary>一颗 Chip 的行公共信息；文件级字段不在这里重复声明。</summary>
public sealed class CsvChipInfo
{
    [CsvField("UiChipNumber", "chip", basic: true)] public int ChipNumber { get; init; }
    [CsvField("UiSlot", "chip", basic: true)] public int SlotNumber { get; init; }
}
