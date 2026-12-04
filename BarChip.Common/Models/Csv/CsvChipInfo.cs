namespace BarChip.Common.Models.Csv;

/// <summary>一颗 Chip 的行公共信息；文件级字段不在这里重复声明。</summary>
public sealed class CsvChipInfo
{
    [DataField("ChipNumber", "UiChipNumber")] public int ChipNumber { get; init; }
    [DataField("SlotNumber", "UiSlot")] public int SlotNumber { get; init; }
}
