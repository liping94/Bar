using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class QualificationViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    private readonly Dictionary<string, GradeNode> _nodes = new();
    private readonly List<GradeNode> _roots = new();
    private readonly List<ConditionBaseItem> _observedPoints = new();
    private ObservableCollection<ConditionBaseItem>? _pointSource;
    private bool _refreshing;
    /// <summary>
    /// 配置参数。
    /// </summary>
    public Qualification? Settings { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 属性集合。
    /// </summary>
    public ObservableCollection<GradeNode> Properties { get; } = new();
    /// <summary>
    /// 当前可见的规则树节点。
    /// </summary>
    public ObservableCollection<GradeNode> VisibleNodes { get; } = new();
    /// <summary>
    /// 配置规则。
    /// </summary>
    public ObservableCollection<QualificationRuleEditor> Rules { get; } = new();
    /// <summary>
    /// LIV 测试配置。
    /// </summary>
    public QualificationGroupEditor Liv { get; }
    /// <summary>
    /// 光谱测试配置。
    /// </summary>
    public QualificationGroupEditor Osa { get; }
    /// <summary>
    /// 是否具有工位。
    /// </summary>
    public bool HasStation => Station is not null;
    /// <summary>
    /// 属性配置摘要。
    /// </summary>
    public string PropertySummary => $"{Liv.AvailableMetrics.Count + Osa.AvailableMetrics.Count} 项可选";
    /// <summary>
    /// 错误说明。
    /// </summary>
    public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否具有错误信息。
    /// </summary>
    public bool HasError => ErrorMessage.Length > 0;
    /// <summary>
    /// 初始化 QualificationViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    public QualificationViewModel(AppContext context) : base(context)
    {
        _context = context;
        Liv = new(QualificationGroup.Liv, () => AddRule(QualificationGroup.Liv));
        Osa = new(QualificationGroup.Osa, () => AddRule(QualificationGroup.Osa));
    }
    /// <summary>
    /// 在工位切换后加载该工位的配置。
    /// </summary>
    /// <param name="station">工位。</param>
    protected override void OnStationChanged(StationCondition? station)
    {
        Detach(); _nodes.Clear(); _roots.Clear(); Properties.Clear(); VisibleNodes.Clear();
        Liv.AvailableMetrics.Clear(); Osa.AvailableMetrics.Clear();
        foreach (var rule in Rules) rule.Dispose(); Rules.Clear(); Liv.Rules.Clear(); Osa.Rules.Clear();
        Settings = station is null ? null : station.Qualification ??= new();
        if (Settings is not null)
        {
            Settings.Normalize();
            Settings.Rules.CollectionChanged += OnRulesChanged;
            Settings.EnabledMetricKeys.CollectionChanged += OnEnabledChanged;
            SynchronizeRules();
            _pointSource = station!.SpectralCondition?.ConditionItems;
            if (_pointSource is not null) CollectionChangedEventManager.AddHandler(_pointSource, OnPointsChanged);
            ObservePoints();
        }
        RefreshCatalogue();
    }
    /// <summary>
    /// 取消当前配置对象的事件订阅。
    /// </summary>
    private void Detach()
    {
        if (Settings is not null)
        {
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
    private void OnRulesChanged(object? sender, NotifyCollectionChangedEventArgs e) { SynchronizeRules(); Edited(); }
    /// <summary>
    /// 同步配置规则。
    /// </summary>
    private void SynchronizeRules()
    {
        if (Settings is null) return;
        foreach (var removed in Rules.Where(r => !Settings.Rules.Contains(r.Model)).ToArray()) { Rules.Remove(removed); removed.Dispose(); }
        for (var i = 0; i < Settings.Rules.Count; i++)
        {
            var model = Settings.Rules[i]; var editor = Rules.FirstOrDefault(r => ReferenceEquals(r.Model, model));
            if (editor is null) Rules.Insert(i, new(model, model.Group == QualificationGroup.Liv ? Liv : Osa, Edited, RemoveRule));
            else if (Rules.IndexOf(editor) != i) Rules.Move(Rules.IndexOf(editor), i);
        }
        Sync(Liv.Rules, Rules.Where(r => r.Model.Group == QualificationGroup.Liv).ToArray());
        Sync(Osa.Rules, Rules.Where(r => r.Model.Group == QualificationGroup.Osa).ToArray());
    }
    /// <summary>
    /// 将编辑状态同步到对应的规则模型。
    /// </summary>
    /// <param name="target">规则作用的目标。</param>
    /// <param name="values">值集合。</param>
    private static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> values)
    {
        foreach (var stale in target.Where(v => !values.Contains(v)).ToArray()) target.Remove(stale);
        for (var i = 0; i < values.Count; i++)
        {
            var index = target.IndexOf(values[i]);
            if (index < 0) target.Insert(i, values[i]); else if (index != i) target.Move(index, i);
        }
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
        if (!_nodes.TryGetValue(key, out var node)) _nodes[key] = node = new(key, depth);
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
            var definitions = Station is null ? Array.Empty<GradeMetricDefinition>() : QualificationService.Metrics(Station);
            foreach (var node in _nodes.Values) node.Children.Clear(); _roots.Clear(); Properties.Clear();
            foreach (var definition in definitions)
            {
                var osa = definition.Target.CollectionPath is not null;
                var group = Group(osa ? "group:osa" : "group:liv", 0, osa ? "OSA 光谱点属性" : "LIV 属性", "");
                if (!_roots.Contains(group)) _roots.Add(group);
                var parent = group;
                if (definition.PointKey is { } pointKey)
                {
                    parent = Group("point:" + pointKey, 1, definition.PointLabel ?? "", "");
                    if (!group.Children.Contains(parent)) group.Children.Add(parent);
                }
                if (!_nodes.TryGetValue(definition.Key, out var leaf))
                    _nodes[definition.Key] = leaf = new(definition.Key, osa ? 2 : 1, ToggleEnabled);
                leaf.Update(definition); leaf.IsEnabled = Settings?.EnabledMetricKeys.Contains(leaf.Key) == true;
                parent.Children.Add(leaf); Properties.Add(leaf);
            }
            if (HasStation && !_roots.Any(n => n.Key == "group:osa")) _roots.Add(Group("group:osa", 0, "OSA 光谱点属性", "尚未配置光谱点"));
            foreach (var group in new[] { Liv, Osa })
                Sync(group.AvailableMetrics, Properties.Where(p => p.IsEnabled && QualificationService.BelongsTo(p.Definition!.Target, group.Group)).ToArray());
            foreach (var rule in Rules) rule.Refresh();
            RefreshTree(); Validate();
        }
        catch (Exception ex)
        {
            Liv.AvailableMetrics.Clear(); Osa.AvailableMetrics.Clear(); Properties.Clear(); VisibleNodes.Clear();
            foreach (var rule in Rules) rule.Refresh(); ErrorMessage = ex.Message;
        }
        finally { _refreshing = false; RefreshState(); }
    }
    /// <summary>
    /// 刷新树形结构。
    /// </summary>
    private void RefreshTree()
    {
        VisibleNodes.Clear();
        void Add(GradeNode node) { VisibleNodes.Add(node); if (node.IsExpanded) foreach (var child in node.Children) Add(child); }
        foreach (var root in _roots) Add(root);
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
    /// 添加规则。
    /// </summary>
    /// <param name="group">分组。</param>
    private void AddRule(QualificationGroup group)
    {
        if (!HasStation || (group == QualificationGroup.Liv ? Liv : Osa).AvailableMetrics.Count == 0) return;
        Settings!.Rules.Add(new() { Group = group });
    }
    /// <summary>
    /// 移除规则。
    /// </summary>
    /// <param name="rule">规则。</param>
    private void RemoveRule(QualificationRule rule) => Settings?.Rules.Remove(rule);
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    private void Validate()
    {
        try { ErrorMessage = Station is null ? "" : QualificationService.Validate(Station).FirstOrDefault() ?? ""; }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }
    /// <summary>
    /// 标记编辑内容变化并刷新相关状态。
    /// </summary>
    private void Edited()
    {
        if (_refreshing) return; Validate(); RefreshState();
        if (Station is not null) _context.NotifyStationConfigurationChanged(Station.Id);
    }
    /// <summary>
    /// 刷新运行状态。
    /// </summary>
    private void RefreshState()
    {
        foreach (var name in new[] { nameof(HasStation), nameof(PropertySummary), nameof(HasError) }) RaisePropertyChanged(name);
        Liv.Refresh(); Osa.Refresh(); EnableAllCommand.NotifyCanExecuteChanged(); DisableAllCommand.NotifyCanExecuteChanged();
    }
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
        if (Settings is null) return; _refreshing = true;
        try { Settings.EnabledMetricKeys.Clear(); if (enabled) foreach (var property in Properties) Settings.EnabledMetricKeys.Add(property.Key); }
        finally { _refreshing = false; }
        RefreshCatalogue(); Edited();
    }
}
