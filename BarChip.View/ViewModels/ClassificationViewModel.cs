using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;

public partial class ClassificationViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    /// <summary>
    /// 初始化 ClassificationViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    public ClassificationViewModel(AppContext context) : base(context) => _context = context;
    private readonly Dictionary<string, GradeNode> _nodes = new();
    private readonly List<GradeNode> _roots = new();
    private readonly List<ConditionBaseItem> _observedPoints = new();
    private ObservableCollection<ConditionBaseItem>? _pointSource;
    private bool _refreshing;
    private ClassificationGrade? _colorTarget;
    /// <summary>
    /// 配置参数。
    /// </summary>
    public Classification? Settings { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 可参与分档的结果属性。
    /// </summary>
    public ObservableCollection<GradeNode> GradeProperties { get; } = new();
    /// <summary>
    /// 当前可见的档位树节点。
    /// </summary>
    public ObservableCollection<GradeNode> VisibleGradeNodes { get; } = new();
    /// <summary>
    /// 当前可用的测试指标。
    /// </summary>
    public ObservableCollection<GradeNode> AvailableMetrics { get; } = new();
    /// <summary>
    /// 配置规则。
    /// </summary>
    public ObservableCollection<ClassificationRuleEditor> Rules { get; } = new();
    /// <summary>
    /// 是否具有工位。
    /// </summary>
    public bool HasStation => Station is not null;
    /// <summary>
    /// 是否具有配置规则。
    /// </summary>
    public bool HasRules => Rules.Count > 0;
    /// <summary>
    /// 属性配置摘要。
    /// </summary>
    public string PropertySummary => $"{GradeProperties.Count} 项属性 · 已启用 {AvailableMetrics.Count} 项";
    /// <summary>
    /// 错误说明。
    /// </summary>
    public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否具有错误信息。
    /// </summary>
    public bool HasError => ErrorMessage.Length > 0;
    /// <summary>
    /// 是否打开颜色选择器。
    /// </summary>
    public bool IsColorPickerOpen { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 颜色编辑草稿。
    /// </summary>
    public Brush ColorDraft { get; set => SetProperty(ref field, value); } = Brushes.Transparent;

    /// <summary>
    /// 在工位切换后加载该工位的配置。
    /// </summary>
    /// <param name="station">工位。</param>
    protected override void OnStationChanged(StationCondition? station)
    {
        Detach(); _nodes.Clear(); _roots.Clear(); GradeProperties.Clear(); AvailableMetrics.Clear(); VisibleGradeNodes.Clear();
        foreach (var rule in Rules) rule.Dispose(); Rules.Clear(); CancelColor();
        Settings = station is null ? null : station.Classification ??= new();
        if (Settings is not null)
        {
            Settings.Normalize();
            foreach (var grade in Settings.Grades) grade.PropertyChanged += OnConfigurationChanged;
            Settings.Rules.CollectionChanged += OnRulesChanged;
            Settings.EnabledMetricKeys.CollectionChanged += OnEnabledChanged;
            foreach (var model in Settings.Rules) Rules.Add(CreateRule(model));
            _pointSource = station!.SpectralCondition?.ConditionItems;
            if (_pointSource is not null) CollectionChangedEventManager.AddHandler(_pointSource, OnPointsChanged);
            ObservePoints();
        }
        RefreshCatalogue();
    }
    /// <summary>
    /// 创建规则。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <returns>根据当前指标建立的分档规则编辑器。</returns>
    private ClassificationRuleEditor CreateRule(ClassificationRule model) => new(model, () => AvailableMetrics, Edited);
    /// <summary>
    /// 取消当前配置对象的事件订阅。
    /// </summary>
    private void Detach()
    {
        if (Settings is not null)
        {
            foreach (var grade in Settings.Grades) grade.PropertyChanged -= OnConfigurationChanged;
            Settings.Rules.CollectionChanged -= OnRulesChanged;
            Settings.EnabledMetricKeys.CollectionChanged -= OnEnabledChanged;
        }
        if (_pointSource is not null) CollectionChangedEventManager.RemoveHandler(_pointSource, OnPointsChanged);
        foreach (var point in _observedPoints) PropertyChangedEventManager.RemoveHandler(point, OnPointChanged, "");
        _observedPoints.Clear(); _pointSource = null;
    }
    /// <summary>
    /// 订阅光谱点集合及其属性变化。
    /// </summary>
    private void ObservePoints()
    {
        foreach (var point in _observedPoints) PropertyChangedEventManager.RemoveHandler(point, OnPointChanged, "");
        _observedPoints.Clear();
        foreach (var point in _pointSource ?? new())
        {
            if (point is null) continue;
            _observedPoints.Add(point); PropertyChangedEventManager.AddHandler(point, OnPointChanged, "");
        }
    }
    /// <summary>
    /// 在测量点集合变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnPointsChanged(object? sender, NotifyCollectionChangedEventArgs e) { ObservePoints(); RefreshCatalogue(); Edited(); }
    /// <summary>
    /// 在测量点变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnPointChanged(object? sender, PropertyChangedEventArgs e) { if (!_refreshing) { RefreshCatalogue(); Edited(); } }
    /// <summary>
    /// 在配置信息变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnConfigurationChanged(object? sender, PropertyChangedEventArgs e) => Edited();
    /// <summary>
    /// 在是否启用变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnEnabledChanged(object? sender, NotifyCollectionChangedEventArgs e) { if (!_refreshing) { RefreshCatalogue(); Edited(); } }
    /// <summary>
    /// 在配置规则变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnRulesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Settings is null) return;
        foreach (var removed in Rules.Where(r => !Settings.Rules.Contains(r.Model)).ToArray()) { Rules.Remove(removed); removed.Dispose(); }
        for (var i = 0; i < Settings.Rules.Count; i++)
        {
            var model = Settings.Rules[i]; model.Normalize();
            var editor = Rules.FirstOrDefault(r => ReferenceEquals(r.Model, model));
            if (editor is null) Rules.Insert(i, CreateRule(model));
            else if (Rules.IndexOf(editor) != i) Rules.Move(Rules.IndexOf(editor), i);
        }
        Edited();
    }
    /// <summary>
    /// 将可选指标按结果类型或测量点分组。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="depth">层级深度。</param>
    /// <param name="title">标题。</param>
    /// <param name="detail">详细信息。</param>
    /// <returns>按结果类型或测量点组织的指标树节点。</returns>
    private GradeNode Group(string key, int depth, string title, string detail)
    {
        if (!_nodes.TryGetValue(key, out var node))
            _nodes[key] = node = new(key, depth) { IsExpanded = key != "group:scalar" || _pointSource?.Count is not > 0 };
        node.SetGroup(title, detail); return node;
    }
    /// <summary>
    /// 刷新规则属性目录。
    /// </summary>
    private void RefreshCatalogue()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            var definitions = Station is null ? Array.Empty<GradeMetricDefinition>() : ClassificationService.Metrics(Station);
            foreach (var node in _nodes.Values) node.Children.Clear();
            _roots.Clear(); GradeProperties.Clear();
            foreach (var definition in definitions)
            {
                var group = Group("group:" + definition.GroupKey, 0, definition.GroupLabel, "");
                if (!_roots.Contains(group)) _roots.Add(group);
                var parent = group;
                if (definition.PointKey is { } pointKey)
                {
                    parent = Group("point:" + pointKey, 1, definition.PointLabel ?? "", "");
                    if (!group.Children.Contains(parent)) group.Children.Add(parent);
                }
                if (!_nodes.TryGetValue(definition.Key, out var leaf))
                    _nodes[definition.Key] = leaf = new(definition.Key, definition.PointKey is null ? 1 : 2, ToggleEnabled);
                leaf.Update(definition); leaf.IsEnabled = Settings?.EnabledMetricKeys.Contains(leaf.Key) == true;
                parent.Children.Add(leaf); GradeProperties.Add(leaf);
            }
            if (Station is not null && !_roots.Any(n => n.Key == "group:" + nameof(ResultItem.OsaPoints)))
                _roots.Add(Group("group:" + nameof(ResultItem.OsaPoints), 0, "光谱点", "尚未配置光谱点"));
            var enabled = GradeProperties.Where(p => p.IsEnabled).ToArray();
            foreach (var stale in AvailableMetrics.Where(p => !enabled.Contains(p)).ToArray()) AvailableMetrics.Remove(stale);
            for (var i = 0; i < enabled.Length; i++)
            {
                var index = AvailableMetrics.IndexOf(enabled[i]);
                if (index < 0) AvailableMetrics.Insert(i, enabled[i]); else if (index != i) AvailableMetrics.Move(index, i);
            }
            foreach (var rule in Rules) rule.Refresh();
            RefreshTree(); Validate();
        }
        catch (Exception ex)
        {
            AvailableMetrics.Clear(); GradeProperties.Clear(); VisibleGradeNodes.Clear();
            foreach (var rule in Rules) rule.Refresh();
            ErrorMessage = ex.Message;
        }
        finally { _refreshing = false; RefreshState(); }
    }
    /// <summary>
    /// 刷新树形结构。
    /// </summary>
    private void RefreshTree()
    {
        VisibleGradeNodes.Clear();
        void Add(GradeNode node) { VisibleGradeNodes.Add(node); if (node.IsExpanded) foreach (var child in node.Children) Add(child); }
        foreach (var node in _roots) Add(node);
    }
    /// <summary>
    /// 切换是否启用。
    /// </summary>
    /// <param name="node">流程节点。</param>
    private void ToggleEnabled(GradeNode node)
    {
        if (_refreshing || Settings is null) return;
        if (node.IsEnabled) { if (!Settings.EnabledMetricKeys.Contains(node.Key)) Settings.EnabledMetricKeys.Add(node.Key); }
        else while (Settings.EnabledMetricKeys.Remove(node.Key)) { }
    }
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    private void Validate()
    {
        try { ErrorMessage = Station is null ? "" : ClassificationService.Validate(Station).FirstOrDefault() ?? ""; }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }
    /// <summary>
    /// 标记编辑内容变化并刷新相关状态。
    /// </summary>
    private void Edited()
    {
        if (_refreshing) return;
        Validate(); RefreshState();
        if (Station is not null) _context.NotifyStationConfigurationChanged(Station.Id);
    }
    /// <summary>
    /// 刷新运行状态。
    /// </summary>
    private void RefreshState()
    {
        foreach (var name in new[] { nameof(HasStation), nameof(HasRules), nameof(PropertySummary), nameof(HasError) }) RaisePropertyChanged(name);
        AddRuleCommand.NotifyCanExecuteChanged(); EnableAllCommand.NotifyCanExecuteChanged(); DisableAllCommand.NotifyCanExecuteChanged();
    }
    /// <summary>
    /// 判断当前配置是否允许添加新规则。
    /// </summary>
    /// <returns>当前配置是否允许添加新规则的判断结果。</returns>
    private bool CanAdd() => HasStation && AvailableMetrics.Count > 0;
    /// <summary>
    /// 添加规则。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAdd))] private void AddRule() => Settings!.Rules.Add(new());
    /// <summary>
    /// 移除规则。
    /// </summary>
    /// <param name="rule">规则。</param>
    [RelayCommand] private void RemoveRule(ClassificationRuleEditor? rule) { if (rule is not null) Settings?.Rules.Remove(rule.Model); }
    /// <summary>
    /// 切换流程节点。
    /// </summary>
    /// <param name="node">流程节点。</param>
    [RelayCommand] private void ToggleNode(GradeNode? node) { if (node?.IsGroup == true) { node.Toggle(); RefreshTree(); } }
    /// <summary>
    /// 启用当前可配置的全部规则。
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasStation))] private void EnableAll() => SetAll(true);
    /// <summary>
    /// 禁用当前可配置的全部规则。
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasStation))] private void DisableAll() => SetAll(false);
    /// <summary>
    /// 设置全部条目。
    /// </summary>
    /// <param name="enabled">是否启用。</param>
    private void SetAll(bool enabled)
    {
        if (Settings is null) return;
        _refreshing = true;
        try { Settings.EnabledMetricKeys.Clear(); if (enabled) foreach (var property in GradeProperties) Settings.EnabledMetricKeys.Add(property.Key); }
        finally { _refreshing = false; }
        RefreshCatalogue(); Edited();
    }
    /// <summary>
    /// 打开颜色选择器。
    /// </summary>
    /// <param name="grade">当前档位配置。</param>
    [RelayCommand] private void OpenColorPicker(ClassificationGrade? grade)
    {
        if (grade is null) return;
        _colorTarget = grade;
        try { ColorDraft = new SolidColorBrush((Color)ColorConverter.ConvertFromString(grade.Color)); }
        catch { ColorDraft = new SolidColorBrush(Colors.SlateBlue); }
        IsColorPickerOpen = true;
    }
    /// <summary>
    /// 确认颜色。
    /// </summary>
    [RelayCommand] private void ConfirmColor()
    {
        if (_colorTarget is not null && ColorDraft is SolidColorBrush brush) _colorTarget.Color = brush.Color.ToString();
        CancelColor();
    }
    /// <summary>
    /// 取消颜色。
    /// </summary>
    [RelayCommand] private void CancelColor() { IsColorPickerOpen = false; _colorTarget = null; }
}
