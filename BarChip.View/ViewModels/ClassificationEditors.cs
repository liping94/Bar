using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using BarChip.View.Conditions;
using BarChip.View.Services;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class GradeNode : BindableBase
{
    private readonly Action<GradeNode>? _toggleEnabled;
    public GradeNode(string key, int depth, Action<GradeNode>? toggleEnabled = null)
    { Key = key; Depth = depth; _toggleEnabled = toggleEnabled; }
    public string Key { get; }
    public int Depth { get; }
    public Thickness Indent => new(10 + Depth * 12, 0, 4, 0);
    public GradeMetricDefinition? Definition { get; private set; }
    public bool IsLeaf => Definition is not null;
    public bool IsGroup => !IsLeaf;
    public string PropertyName { get; private set => SetProperty(ref field, value); } = "";
    public string DisplayName { get; private set => SetProperty(ref field, value); } = "";
    public string SelectionLabel => Definition?.SelectionLabel ?? DisplayName;
    public string PropertyPath => Definition?.PropertyPath ?? PropertyName;
    public ObservableCollection<GradeNode> Children { get; } = new();
    public bool IsExpanded { get; set => SetProperty(ref field, value); } = true;
    public string Chevron => IsExpanded ? "⌄" : "›";
    public bool IsEnabled { get; set { if (SetProperty(ref field, value)) _toggleEnabled?.Invoke(this); } }
    public void Update(GradeMetricDefinition definition)
    {
        Definition = definition; PropertyName = definition.PropertyName; DisplayName = definition.DisplayName;
        foreach (var name in new[] { nameof(IsLeaf), nameof(IsGroup), nameof(SelectionLabel), nameof(PropertyPath) }) RaisePropertyChanged(name);
    }
    public void SetGroup(string name, string display) { PropertyName = name; DisplayName = display; }
    public void Toggle() { IsExpanded = !IsExpanded; RaisePropertyChanged(nameof(Chevron)); }
}

public sealed class ClassificationRangeEditor : BindableBase, IDisposable
{
    public ClassificationRange Model { get; }
    private readonly Action _edited;
    private bool _writing;
    private string _min, _max;
    public ClassificationRangeEditor(ClassificationRange model, Action edited)
    {
        Model = model; _edited = edited;
        _min = Format(model.Min); _max = Format(model.Max); model.PropertyChanged += OnChanged;
    }
    public string Min { get => _min; set { if (SetProperty(ref _min, value)) Write(); } }
    public string Max { get => _max; set { if (SetProperty(ref _max, value)) Write(); } }
    public bool IsInvalid => Model.Min is not double min || Model.Max is not double max || !double.IsFinite(min) || !double.IsFinite(max) || min >= max;
    private static string Format(double? number) => number?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    private static double? Parse(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) && double.IsFinite(value) ? value : null;
    private void Write()
    {
        _writing = true;
        try { Model.Min = Parse(Min); Model.Max = Parse(Max); }
        finally { _writing = false; }
        RaisePropertyChanged(nameof(IsInvalid)); _edited();
    }
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_writing) return;
        _min = Format(Model.Min); _max = Format(Model.Max);
        RaisePropertyChanged(nameof(Min)); RaisePropertyChanged(nameof(Max)); RaisePropertyChanged(nameof(IsInvalid)); _edited();
    }
    public void Clear()
    {
        _writing = true; Model.Min = Model.Max = null; _writing = false; _min = _max = "";
        RaisePropertyChanged(nameof(Min)); RaisePropertyChanged(nameof(Max)); RaisePropertyChanged(nameof(IsInvalid));
    }
    public void Dispose() => Model.PropertyChanged -= OnChanged;
}

public sealed class ClassificationRuleEditor : BindableBase, IDisposable
{
    private readonly Func<IReadOnlyList<GradeNode>> _metrics;
    private readonly Action _edited;
    private bool _writing;
    public ClassificationRule Model { get; }
    public ObservableCollection<ClassificationRangeEditor> Ranges { get; }
    public ClassificationRuleEditor(ClassificationRule model, Func<IReadOnlyList<GradeNode>> metrics, Action edited)
    {
        Model = model; _metrics = metrics; _edited = edited;
        Ranges = new(model.Ranges.Select(r => new ClassificationRangeEditor(r, edited)));
        Model.PropertyChanged += OnChanged;
    }
    public bool IsEnabled { get => Model.IsEnabled; set => Model.IsEnabled = value; }
    public GradeNode? SelectedMetric
    {
        get => _metrics().FirstOrDefault(m => m.Definition?.Target == Model.Target);
        set
        {
            // ItemsSource 移除选中项时 WPF 会回写 null，不得因此丢失目标与范围。
            if (value?.Definition is null || !_metrics().Contains(value) || value.Definition.Target == Model.Target) return;
            _writing = true;
            try { Model.Target = value.Definition.Target; foreach (var range in Ranges) range.Clear(); }
            finally { _writing = false; }
            Refresh(); _edited();
        }
    }
    public bool CanEditRange => IsEnabled && SelectedMetric is not null;
    public bool HasMissingSelection => Model.Target is not null && SelectedMetric is null;
    public string SelectionHint => !IsEnabled ? "不参与分档 · 配置保留"
        : HasMissingSelection ? "属性停用或点位缺失 · 原范围保留" : Model.Target is null ? "请选择判断项" : "";
    public string PropertyPath => SelectedMetric?.PropertyPath ?? (Model.Target is { } target ? $"{target.CollectionPath ?? ""}{(target.PointId is null ? "" : "[缺失点位]")}{(target.CollectionPath is null ? "" : ".")}{target.MemberPath}" : "");
    public void Refresh()
    {
        foreach (var name in new[] { nameof(IsEnabled), nameof(SelectedMetric), nameof(CanEditRange), nameof(HasMissingSelection), nameof(SelectionHint), nameof(PropertyPath) }) RaisePropertyChanged(name);
    }
    private void OnChanged(object? sender, PropertyChangedEventArgs e) { if (!_writing) { Refresh(); _edited(); } }
    public void Dispose() { Model.PropertyChanged -= OnChanged; foreach (var range in Ranges) range.Dispose(); }
}
