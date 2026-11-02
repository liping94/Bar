namespace BarChip.View.Models.Csv;

/// <summary>
/// CSV 字段的标签与显示色调。
/// </summary>
/// <param name="Label">显示标签。</param>
/// <param name="Tone">提示信息的显示色调。</param>
public sealed record CsvPreviewToken(string Label, string Tone);
