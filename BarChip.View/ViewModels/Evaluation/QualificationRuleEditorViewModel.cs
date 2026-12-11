using System.ComponentModel;
using System.Globalization;
using BarChip.View.Conditions;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels.Evaluation;

public sealed class QualificationRuleEditorViewModel : Share.Localization.LocalizedBindableBase, IDisposable
{
    private readonly Action _edited;
    private readonly Action<QualificationRule> _remove;
    private bool _writing;
    private string _min, _max, _identifier;
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public QualificationRule Model { get; }
    /// <summary>
    /// 所有判断行共用的已启用属性。
    /// </summary>
    public IReadOnlyList<GradeNodeViewModel> AvailableMetrics { get; }
    /// <summary>
    /// 移除选中项命令。
    /// </summary>
    public RelayCommand RemoveCommand { get; }
    /// <summary>
    /// 初始化 QualificationRuleEditorViewModel 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="availableMetrics">所有已启用的判断属性。</param>
    /// <param name="edited">编辑发生后的回调。</param>
    /// <param name="remove">移除选中项。</param>
    public QualificationRuleEditorViewModel(QualificationRule model, IReadOnlyList<GradeNodeViewModel> availableMetrics, Action edited, Action<QualificationRule> remove)
    {
        Model = model; AvailableMetrics = availableMetrics; _edited = edited; _remove = remove;
        _min = Format(model.Min); _max = Format(model.Max); _identifier = model.Identifier ?? "";
        RemoveCommand = new(() => _remove(Model)); Model.PropertyChanged += OnChanged;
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
        get => AvailableMetrics.FirstOrDefault(m => m.Definition!.Target == Model.Target);
        set
        {
            // 下拉来源移除时 WPF 回写 null，必须保留目标及范围以便重新启用恢复。
            if (value?.Definition is null || !AvailableMetrics.Contains(value) || value.Definition.Target == Model.Target) return;
            _writing = true;
            try { Model.Target = value.Definition.Target; Model.Min = Model.Max = null; Model.Identifier = null; _min = _max = _identifier = ""; }
            finally { _writing = false; }
            Refresh(); _edited();
        }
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
    /// 该判断项的自定义标识；留空时默认使用当前指标默认标识。
    /// </summary>
    public string Identifier
    {
        get => _identifier;
        set
        {
            if (!SetProperty(ref _identifier, value)) return;
            _writing = true;
            try { Model.Identifier = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }
            finally { _writing = false; }
            _edited();
        }
    }
    /// <summary>
    /// 当前选中指标的默认标识。
    /// </summary>
    public string DefaultIdentifier => SelectedMetric?.DefaultIdentifier ?? "";
    /// <summary>
    /// 是否允许修改档位。
    /// </summary>
    public bool CanEditRange => IsEnabled && SelectedMetric is not null;
    /// <summary>
    /// 当前选择是否引用了不存在的条目。
    /// </summary>
    public bool HasMissingSelection => Model.Target is not null && SelectedMetric is null;
    /// <summary>
    /// 数值范围是否无效。
    /// </summary>
    public bool IsInvalidRange => CanEditRange && (Model.Min is not double min || Model.Max is not double max
        || !double.IsFinite(min) || !double.IsFinite(max) || min > max);
    /// <summary>
    /// 选择操作提示。
    /// </summary>
    [Language.LocalizedProperty] public string SelectionHint => !IsEnabled ? Language.LangService.Instance.GetValue("UiEvaluationDisabledSettingsRetained")
        : HasMissingSelection ? Language.LangService.Instance.GetValue("UiPropertyUnavailableRangesRetained") : Model.Target is null ? Language.LangService.Instance.GetValue("UiSelectACriterion") : "";
    /// <summary>
    /// 档位选择提示。
    /// </summary>
    [Language.LocalizedProperty] public string RangeHint => IsInvalidRange ? Language.LangService.Instance.GetValue("UiEnterAValidRangeWithMinMax") : "";
    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="v">待转换的数值。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(double? v) => v?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    /// <summary>
    /// 将文本解析为配置或数值。
    /// </summary>
    /// <param name="v">待转换的数值。</param>
    /// <returns>解析后的可空数值。</returns>
    private static double? Parse(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.CurrentCulture, out var n) && double.IsFinite(n) ? n : null;
    /// <summary>
    /// 向指定目标写入数据。
    /// </summary>
    private void Write()
    {
        _writing = true;
        try { Model.Min = Parse(Min); Model.Max = Parse(Max); }
        finally { _writing = false; }
        Refresh(); _edited();
    }
    /// <summary>
    /// 在属性变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_writing) return;
        if (e.PropertyName is nameof(Model.Min) or nameof(Model.Max)) { _min = Format(Model.Min); _max = Format(Model.Max); }
        else if (e.PropertyName == nameof(Model.Identifier)) { _identifier = Model.Identifier ?? ""; }
        Refresh(); _edited();
    }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    public void Refresh()
    {
        foreach (var name in new[] { nameof(IsEnabled), nameof(SelectedMetric), nameof(Min), nameof(Max), nameof(Identifier), nameof(DefaultIdentifier), nameof(CanEditRange),
            nameof(HasMissingSelection), nameof(IsInvalidRange), nameof(SelectionHint), nameof(RangeHint) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() => Model.PropertyChanged -= OnChanged;
}
