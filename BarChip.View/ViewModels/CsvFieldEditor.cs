using FileOperation.Csv;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class CsvFieldEditor : BindableBase
{
    public event EventHandler? Edited;
    public string ColumnName { get; set { if (SetProperty(ref field, value)) Edited?.Invoke(this, EventArgs.Empty); } } = "";
    public string PropertyName { get; set { if (SetProperty(ref field, value)) Edited?.Invoke(this, EventArgs.Empty); } } = "";
    public bool Side { get; set { if (SetProperty(ref field, value)) Edited?.Invoke(this, EventArgs.Empty); } }
    public int Number { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(OrderText)); } }
    public string OrderText => Number.ToString("00");
    public bool IsDropTarget { get; set => SetProperty(ref field, value); }
    public CsvItem Snapshot() => new() { ColumnName = ColumnName, PropertyName = PropertyName, Side = Side };
}

public sealed class CsvConditionEditor : BindableBase
{
    public event EventHandler? Edited;
    public string Key { get; init; } = "";
    public string Test { get; init; } = "";
    public string Value { get; set { if (SetProperty(ref field, value)) Edited?.Invoke(this, EventArgs.Empty); } } = "";
}
