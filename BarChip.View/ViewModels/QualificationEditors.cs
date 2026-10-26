using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class QualificationGroupEditor : BindableBase
{
    public QualificationGroup Group { get; }
    public string Title => Group == QualificationGroup.Liv ? "LIV 测试结果" : "OSA 测试结果";
    public ObservableCollection<GradeNode> AvailableMetrics { get; } = new();
    public ObservableCollection<QualificationRuleEditor> Rules { get; } = new();
    public RelayCommand AddRuleCommand { get; }
    public string Summary => $"参与判断 {Rules.Count(r => r.IsEnabled)} / {Rules.Count} 行";
    public bool IsEmpty => Rules.Count == 0;
    public QualificationGroupEditor(QualificationGroup group, Action add)
    { Group = group; AddRuleCommand = new(add, () => AvailableMetrics.Count > 0); }
    public void Refresh()
    {
        foreach (var name in new[] { nameof(Summary), nameof(IsEmpty) }) RaisePropertyChanged(name);
        AddRuleCommand.NotifyCanExecuteChanged();
    }
}

public sealed class QualificationRuleEditor : BindableBase, IDisposable
{
    private readonly Action _edited;
    private readonly Action<QualificationRule> _remove;
    private bool _writing;
    private string _min, _max;
    public QualificationRule Model { get; }
    public QualificationGroupEditor Owner { get; }
    public RelayCommand RemoveCommand { get; }
    public QualificationRuleEditor(QualificationRule model, QualificationGroupEditor owner, Action edited, Action<QualificationRule> remove)
    {
        Model = model; Owner = owner; _edited = edited; _remove = remove;
        _min = Format(model.Min); _max = Format(model.Max);
        RemoveCommand = new(() => _remove(Model)); Model.PropertyChanged += OnChanged;
    }
    public bool IsEnabled { get => Model.IsEnabled; set => Model.IsEnabled = value; }
    public GradeNode? SelectedMetric
    {
        get => Owner.AvailableMetrics.FirstOrDefault(m => m.Definition!.Target == Model.Target);
        set
        {
            // 下拉来源移除时 WPF 回写 null，必须保留目标及范围以便重新启用恢复。
            if (value?.Definition is null || !Owner.AvailableMetrics.Contains(value) || value.Definition.Target == Model.Target) return;
            _writing = true;
            try { Model.Target = value.Definition.Target; Model.Min = Model.Max = null; _min = _max = ""; }
            finally { _writing = false; }
            Refresh(); _edited();
        }
    }
    public string Min { get => _min; set { if (SetProperty(ref _min, value)) Write(); } }
    public string Max { get => _max; set { if (SetProperty(ref _max, value)) Write(); } }
    public bool CanEditRange => IsEnabled && SelectedMetric is not null;
    public bool HasMissingSelection => Model.Target is not null && SelectedMetric is null;
    public bool IsInvalidRange => CanEditRange && (Model.Min is not double min || Model.Max is not double max
        || !double.IsFinite(min) || !double.IsFinite(max) || min > max);
    public string SelectionHint => !IsEnabled ? "不参与判断 · 配置保留"
        : HasMissingSelection ? "属性不可用 · 原范围保留" : Model.Target is null ? "请选择判断项" : "";
    public string RangeHint => IsInvalidRange ? "请填写有效范围，Min ≤ Max" : "";
    private static string Format(double? v) => v?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    private static double? Parse(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.CurrentCulture, out var n) && double.IsFinite(n) ? n : null;
    private void Write()
    {
        _writing = true;
        try { Model.Min = Parse(Min); Model.Max = Parse(Max); }
        finally { _writing = false; }
        Refresh(); _edited();
    }
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_writing) return;
        if (e.PropertyName is nameof(Model.Min) or nameof(Model.Max)) { _min = Format(Model.Min); _max = Format(Model.Max); }
        Refresh(); _edited();
    }
    public void Refresh()
    {
        foreach (var name in new[] { nameof(IsEnabled), nameof(SelectedMetric), nameof(Min), nameof(Max), nameof(CanEditRange),
            nameof(HasMissingSelection), nameof(IsInvalidRange), nameof(SelectionHint), nameof(RangeHint) }) RaisePropertyChanged(name);
    }
    public void Dispose() => Model.PropertyChanged -= OnChanged;
}
