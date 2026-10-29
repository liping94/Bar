using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using BarChip.View.Conditions;
using BarChip.View.Services;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class GradeNode : BarChip.Share.Localization.LocalizedBindableBase
{
    private readonly Action<GradeNode>? _toggleEnabled;
    /// <summary>
    /// 初始化 GradeNode 实例。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="depth">层级深度。</param>
    /// <param name="toggleEnabled">切换规则启用状态的回调。</param>
    public GradeNode(string key, int depth, Action<GradeNode>? toggleEnabled = null)
    { Key = key; Depth = depth; _toggleEnabled = toggleEnabled; }
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; }
    /// <summary>
    /// 层级深度。
    /// </summary>
    public int Depth { get; }
    /// <summary>
    /// 层级缩进。
    /// </summary>
    public Thickness Indent => new(10 + Depth * 12, 0, 4, 0);
    /// <summary>
    /// 配置定义。
    /// </summary>
    public GradeMetricDefinition? Definition { get; private set; }
    /// <summary>
    /// 是否为叶子节点。
    /// </summary>
    public bool IsLeaf => Definition is not null;
    /// <summary>
    /// 是否分组。
    /// </summary>
    public bool IsGroup => !IsLeaf;
    /// <summary>
    /// 属性元数据名称。
    /// </summary>
    public string PropertyName { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 显示名称。
    /// </summary>
    public string DisplayName { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 当前选择标签。
    /// </summary>
    public string SelectionLabel => Definition?.SelectionLabel ?? DisplayName;
    /// <summary>
    /// 属性元数据路径。
    /// </summary>
    public string PropertyPath => Definition?.PropertyPath ?? PropertyName;
    /// <summary>
    /// 子级对象集合。
    /// </summary>
    public ObservableCollection<GradeNode> Children { get; } = new();
    /// <summary>
    /// 是否展开。
    /// </summary>
    public bool IsExpanded { get; set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 展开或折叠箭头。
    /// </summary>
    public string Chevron => IsExpanded ? "⌄" : "›";
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled { get; set { if (SetProperty(ref field, value)) _toggleEnabled?.Invoke(this); } }
    /// <summary>
    /// 更新当前对象的显示或运行状态。
    /// </summary>
    /// <param name="definition">配置定义。</param>
    public void Update(GradeMetricDefinition definition)
    {
        Definition = definition; PropertyName = definition.PropertyName; DisplayName = definition.DisplayName;
        foreach (var name in new[] { nameof(IsLeaf), nameof(IsGroup), nameof(SelectionLabel), nameof(PropertyPath) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 设置分组。
    /// </summary>
    /// <param name="name">名称。</param>
    /// <param name="display">界面说明文字。</param>
    public void SetGroup(string name, string display) { PropertyName = name; DisplayName = display; }
    /// <summary>
    /// 切换当前选项的状态。
    /// </summary>
    public void Toggle() { IsExpanded = !IsExpanded; RaisePropertyChanged(nameof(Chevron)); }
}

public sealed class ClassificationRangeEditor : BarChip.Share.Localization.LocalizedBindableBase, IDisposable
{
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public ClassificationRange Model { get; }
    private readonly Action _edited;
    private bool _writing;
    private string _min, _max;
    /// <summary>
    /// 初始化 ClassificationRangeEditor 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="edited">编辑发生后的回调。</param>
    public ClassificationRangeEditor(ClassificationRange model, Action edited)
    {
        Model = model; _edited = edited;
        _min = Format(model.Min); _max = Format(model.Max); model.PropertyChanged += OnChanged;
    }
    /// <summary>
    /// 下限值。
    /// </summary>
    public string Min { get => _min; set { if (SetProperty(ref _min, value)) Write(); } }
    /// <summary>
    /// 上限值。
    /// </summary>
    public string Max { get => _max; set { if (SetProperty(ref _max, value)) Write(); } }
    /// <summary>
    /// 当前配置是否无效。
    /// </summary>
    public bool IsInvalid => Model.Min is not double min || Model.Max is not double max || !double.IsFinite(min) || !double.IsFinite(max) || min >= max;
    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="number">数值或序号。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(double? number) => number?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    /// <summary>
    /// 将文本解析为配置或数值。
    /// </summary>
    /// <param name="text">文本内容。</param>
    /// <returns>解析后的可空数值。</returns>
    private static double? Parse(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) && double.IsFinite(value) ? value : null;
    /// <summary>
    /// 向指定目标写入数据。
    /// </summary>
    private void Write()
    {
        _writing = true;
        try { Model.Min = Parse(Min); Model.Max = Parse(Max); }
        finally { _writing = false; }
        RaisePropertyChanged(nameof(IsInvalid)); _edited();
    }
    /// <summary>
    /// 在属性变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_writing) return;
        _min = Format(Model.Min); _max = Format(Model.Max);
        RaisePropertyChanged(nameof(Min)); RaisePropertyChanged(nameof(Max)); RaisePropertyChanged(nameof(IsInvalid)); _edited();
    }
    /// <summary>
    /// 清除当前内容和选择状态。
    /// </summary>
    public void Clear()
    {
        _writing = true; Model.Min = Model.Max = null; _writing = false; _min = _max = "";
        RaisePropertyChanged(nameof(Min)); RaisePropertyChanged(nameof(Max)); RaisePropertyChanged(nameof(IsInvalid));
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() => Model.PropertyChanged -= OnChanged;
}

public sealed class ClassificationRuleEditor : BarChip.Share.Localization.LocalizedBindableBase, IDisposable
{
    private readonly Func<IReadOnlyList<GradeNode>> _metrics;
    private readonly Action _edited;
    private bool _writing;
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public ClassificationRule Model { get; }
    /// <summary>
    /// 范围集合。
    /// </summary>
    public ObservableCollection<ClassificationRangeEditor> Ranges { get; }
    /// <summary>
    /// 初始化 ClassificationRuleEditor 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="metrics">共用的输出指标键。</param>
    /// <param name="edited">编辑发生后的回调。</param>
    public ClassificationRuleEditor(ClassificationRule model, Func<IReadOnlyList<GradeNode>> metrics, Action edited)
    {
        Model = model; _metrics = metrics; _edited = edited;
        Ranges = new(model.Ranges.Select(r => new ClassificationRangeEditor(r, edited)));
        Model.PropertyChanged += OnChanged;
    }
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled { get => Model.IsEnabled; set => Model.IsEnabled = value; }
    /// <summary>
    /// 当前选中的测试指标。
    /// </summary>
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
    [BarChip.Language.LocalizedProperty] public string SelectionHint => !IsEnabled ? BarChip.Language.LangService.Instance.GetValue("UiBinningDisabledSettingsRetained")
        : HasMissingSelection ? BarChip.Language.LangService.Instance.GetValue("UiPropertyDisabledOrPointMissingRangesRetained") : Model.Target is null ? BarChip.Language.LangService.Instance.GetValue("UiSelectACriterion") : "";
    /// <summary>
    /// 属性元数据路径。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PropertyPath => SelectedMetric?.PropertyPath ?? (Model.Target is { } target ? $"{target.CollectionId ?? ""}{(target.PointId is null ? "" : BarChip.Language.LangService.Instance.GetValue("UiMissingPoint"))}{(target.CollectionId is null ? "" : ".")}{target.MetricId}" : "");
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
