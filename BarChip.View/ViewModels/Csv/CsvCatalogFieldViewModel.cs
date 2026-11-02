using BarChip.View.Services.Csv;

namespace BarChip.View.ViewModels.Csv;

/// <summary>目录只选择固定模型已有字段，不展示技术来源或属性路径。</summary>
public sealed class CsvCatalogFieldViewModel(CsvPublicField metadata, string sample, bool added, Action changed) : Share.Localization.LocalizedBindableBase
{
    public string Id => metadata.Id;
    [Language.LocalizedProperty] public string Label => metadata.Label;
    public string Sample { get; } = sample;
    public bool CanAdd { get; } = !added;
    public bool Added { get; } = added;
    public bool Selected { get; set { if (SetProperty(ref field, value)) changed(); } }
}
