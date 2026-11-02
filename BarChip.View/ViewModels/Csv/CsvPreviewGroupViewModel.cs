using Prism.Mvvm;

namespace BarChip.View.ViewModels.Csv;

public sealed class CsvPreviewGroupViewModel : BindableBase
{
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; init; } = "";
    /// <summary>
    /// 分组标识。
    /// </summary>
    public string GroupId { get; init; } = "common";
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 提示信息的显示色调。
    /// </summary>
    public string Tone { get; set => SetProperty(ref field, value); } = "common";
    /// <summary>
    /// 宽度。
    /// </summary>
    public double Width { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否工位。
    /// </summary>
    public bool IsStation => GroupId != "common";
}
