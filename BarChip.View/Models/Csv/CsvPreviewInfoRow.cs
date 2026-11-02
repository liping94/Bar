namespace BarChip.View.Models.Csv;

/// <summary>
/// CSV 文件说明区的预览行。
/// </summary>
/// <param name="Number">数值或序号。</param>
/// <param name="Label">显示标签。</param>
/// <param name="Value">当前值。</param>
/// <param name="Blank">说明区与数据表之间是否保留空行。</param>
public sealed record CsvPreviewInfoRow(int Number, string Label, string Value, bool Blank,
    string FieldId = "")
{
    public bool CanMove => FieldId.Length > 0;
    /// <summary>
    /// 高度。
    /// </summary>
    public double Height => Blank ? 25 : 39;
}
