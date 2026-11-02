namespace BarChip.View.Models.Csv;

/// <summary>
/// CSV 数据表的预览行。
/// </summary>
/// <param name="Number">数值或序号。</param>
/// <param name="Cells">按列顺序排列的单元格文本。</param>
/// <param name="Alternate">是否使用交替行背景。</param>
public sealed record CsvPreviewDataRow(int Number, IReadOnlyList<string> Cells, bool Alternate);
