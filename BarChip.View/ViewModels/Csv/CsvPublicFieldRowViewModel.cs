using Prism.Mvvm;

namespace BarChip.View.ViewModels.Csv;

/// <summary>一个公共字段的一行，两个位置开关共用同一个稳定身份。</summary>
public sealed class CsvPublicFieldRowViewModel(string id, Action<string, bool, bool> change) : BindableBase
{
    private bool _sync;
    public string Id { get; } = id;
    public string Label { get; private set => SetProperty(ref field, value); } = "";
    public bool CanPlaceAtTop { get; private set => SetProperty(ref field, value); }
    public bool AtTop { get; set { if (SetProperty(ref field, value) && !_sync) change(Id, value, InRows); } }
    public bool InRows { get; set { if (SetProperty(ref field, value) && !_sync) change(Id, AtTop, value); } }

    internal void Update(string label, bool top, bool rows, bool canPlaceAtTop)
    {
        _sync = true;
        try { Label = label; AtTop = top; InRows = rows; CanPlaceAtTop = canPlaceAtTop; }
        finally { _sync = false; }
    }
}

public sealed record CsvPublicFieldGroupViewModel(string Label, IReadOnlyList<CsvPublicFieldRowViewModel> Fields);
