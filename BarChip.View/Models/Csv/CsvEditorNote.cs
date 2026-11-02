namespace BarChip.View.Models.Csv;

/// <summary>
/// 文件说明行的编辑定位信息。
/// </summary>
/// <param name="Index">从零开始的索引。</param>
/// <param name="Label">显示标签。</param>
public sealed record CsvEditorNote(int Index, string Label);
