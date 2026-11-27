namespace BarChip.Common.Models.Csv;

/// <summary>一颗 Chip 的行公共信息；文件级字段不在这里重复声明。</summary>
public sealed class CsvChipInfo
{
    [CsvTemplateField("UiChipNumber", Id = "ChipNumber")] public int ChipNumber { get; init; }
    [CsvTemplateField("UiSlot", Id = "SlotNumber")] public int SlotNumber { get; init; }
}
