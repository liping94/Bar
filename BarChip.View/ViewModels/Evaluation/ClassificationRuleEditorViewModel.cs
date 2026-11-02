using System.Collections.ObjectModel;
using System.ComponentModel;
using BarChip.View.Conditions;

namespace BarChip.View.ViewModels.Evaluation;

public sealed class ClassificationRuleEditorViewModel : Share.Localization.LocalizedBindableBase, IDisposable
{
    private readonly Func<IReadOnlyList<GradeNodeViewModel>> _metrics;
    private readonly Action _edited;
    private bool _writing;
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public ClassificationRule Model { get; }
    /// <summary>
    /// 范围集合。
    /// </summary>
    public ObservableCollection<ClassificationRangeEditorViewModel> Ranges { get; }
    /// <summary>
    /// 初始化 ClassificationRuleEditorViewModel 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="metrics">共用的输出指标键。</param>
    /// <param name="edited">编辑发生后的回调。</param>
    public ClassificationRuleEditorViewModel(ClassificationRule model, Func<IReadOnlyList<GradeNodeViewModel>> metrics, Action edited)
    {
        Model = model; _metrics = metrics; _edited = edited;
        Ranges = new(model.Ranges.Select(r => new ClassificationRangeEditorViewModel(r, edited)));
        Model.PropertyChanged += OnChanged;
    }
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled { get => Model.IsEnabled; set => Model.IsEnabled = value; }
    /// <summary>
    /// 当前选中的测试指标。
    /// </summary>
    public GradeNodeViewModel? SelectedMetric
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
    /// <summary>
    /// 是否允许修改档位。
    /// </summary>
    public bool CanEditRange => IsEnabled && SelectedMetric is not null;
    /// <summary>
    /// 当前选择是否引用了不存在的条目。
    /// </summary>
    public bool HasMissingSelection => Model.Target is not null && SelectedMetric is null;
    /// <summary>
    /// 选择操作提示。
    /// </summary>
    [Language.LocalizedProperty] public string SelectionHint => !IsEnabled ? Language.LangService.Instance.GetValue("UiBinningDisabledSettingsRetained")
        : HasMissingSelection ? Language.LangService.Instance.GetValue("UiPropertyDisabledOrPointMissingRangesRetained") : Model.Target is null ? Language.LangService.Instance.GetValue("UiSelectACriterion") : "";
    /// <summary>
    /// 属性元数据路径。
    /// </summary>
    [Language.LocalizedProperty] public string PropertyPath => SelectedMetric?.PropertyPath ?? (Model.Target is { } target ? $"{target.CollectionId ?? ""}{(target.PointId is null ? "" : Language.LangService.Instance.GetValue("UiMissingPoint"))}{(target.CollectionId is null ? "" : ".")}{target.MetricId}" : "");
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    public void Refresh()
    {
        foreach (var name in new[] { nameof(IsEnabled), nameof(SelectedMetric), nameof(CanEditRange), nameof(HasMissingSelection), nameof(SelectionHint), nameof(PropertyPath) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 在属性变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnChanged(object? sender, PropertyChangedEventArgs e) { if (!_writing) { Refresh(); _edited(); } }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() { Model.PropertyChanged -= OnChanged; foreach (var range in Ranges) range.Dispose(); }
}
