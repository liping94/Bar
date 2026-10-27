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
    /// <summary>
    /// 分组。
    /// </summary>
    public QualificationGroup Group { get; }
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title => Group == QualificationGroup.Liv ? "LIV 测试结果" : "OSA 测试结果";
    /// <summary>
    /// 当前可用的测试指标。
    /// </summary>
    public ObservableCollection<GradeNode> AvailableMetrics { get; } = new();
    /// <summary>
    /// 配置规则。
    /// </summary>
    public ObservableCollection<QualificationRuleEditor> Rules { get; } = new();
    /// <summary>
    /// 添加判定规则的命令。
    /// </summary>
    public RelayCommand AddRuleCommand { get; }
    /// <summary>
    /// 摘要信息。
    /// </summary>
    public string Summary => $"参与判断 {Rules.Count(r => r.IsEnabled)} / {Rules.Count} 行";
    /// <summary>
    /// 是否没有有效内容。
    /// </summary>
    public bool IsEmpty => Rules.Count == 0;
    /// <summary>
    /// 初始化 QualificationGroupEditor 实例。
    /// </summary>
    /// <param name="group">分组。</param>
    /// <param name="add">新增条目的回调。</param>
    public QualificationGroupEditor(QualificationGroup group, Action add)
    { Group = group; AddRuleCommand = new(add, () => AvailableMetrics.Count > 0); }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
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
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public QualificationRule Model { get; }
    /// <summary>
    /// 所属对象。
    /// </summary>
    public QualificationGroupEditor Owner { get; }
    /// <summary>
    /// 移除选中项命令。
    /// </summary>
    public RelayCommand RemoveCommand { get; }
    /// <summary>
    /// 初始化 QualificationRuleEditor 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="owner">所属对象。</param>
    /// <param name="edited">编辑发生后的回调。</param>
    /// <param name="remove">移除选中项。</param>
    public QualificationRuleEditor(QualificationRule model, QualificationGroupEditor owner, Action edited, Action<QualificationRule> remove)
    {
        Model = model; Owner = owner; _edited = edited; _remove = remove;
        _min = Format(model.Min); _max = Format(model.Max);
        RemoveCommand = new(() => _remove(Model)); Model.PropertyChanged += OnChanged;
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
    /// <summary>
    /// 下限值。
    /// </summary>
    public string Min { get => _min; set { if (SetProperty(ref _min, value)) Write(); } }
    /// <summary>
    /// 上限值。
    /// </summary>
    public string Max { get => _max; set { if (SetProperty(ref _max, value)) Write(); } }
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
    public string SelectionHint => !IsEnabled ? "不参与判断 · 配置保留"
        : HasMissingSelection ? "属性不可用 · 原范围保留" : Model.Target is null ? "请选择判断项" : "";
    /// <summary>
    /// 档位选择提示。
    /// </summary>
    public string RangeHint => IsInvalidRange ? "请填写有效范围，Min ≤ Max" : "";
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
        Refresh(); _edited();
    }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    public void Refresh()
    {
        foreach (var name in new[] { nameof(IsEnabled), nameof(SelectedMetric), nameof(Min), nameof(Max), nameof(CanEditRange),
            nameof(HasMissingSelection), nameof(IsInvalidRange), nameof(SelectionHint), nameof(RangeHint) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() => Model.PropertyChanged -= OnChanged;
}
