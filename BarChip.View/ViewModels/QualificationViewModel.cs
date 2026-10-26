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
    public Qualification? Settings { get; private set => SetProperty(ref field, value); }
    public ObservableCollection<GradeNode> Properties { get; } = new();
    public ObservableCollection<GradeNode> VisibleNodes { get; } = new();
    public ObservableCollection<QualificationRuleEditor> Rules { get; } = new();
    public QualificationGroupEditor Liv { get; }
    public QualificationGroupEditor Osa { get; }
    public bool HasStation => Station is not null;
    public string PropertySummary => $"{Liv.AvailableMetrics.Count + Osa.AvailableMetrics.Count} 项可选";
    public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
    public bool HasError => ErrorMessage.Length > 0;
    public QualificationViewModel(AppContext context) : base(context)
    {
        _context = context;
        Liv = new(QualificationGroup.Liv, () => AddRule(QualificationGroup.Liv));
        Osa = new(QualificationGroup.Osa, () => AddRule(QualificationGroup.Osa));
    }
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
    private void OnPointsChanged(object? sender, NotifyCollectionChangedEventArgs e) { ObservePoints(); RefreshCatalogue(); Edited(); }
    private void OnPointChanged(object? sender, PropertyChangedEventArgs e) { if (!_refreshing) { RefreshCatalogue(); Edited(); } }
    private void OnEnabledChanged(object? sender, NotifyCollectionChangedEventArgs e) { if (!_refreshing) { RefreshCatalogue(); Edited(); } }
    private void OnRulesChanged(object? sender, NotifyCollectionChangedEventArgs e) { SynchronizeRules(); Edited(); }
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
    private static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> values)
    {
        foreach (var stale in target.Where(v => !values.Contains(v)).ToArray()) target.Remove(stale);
        for (var i = 0; i < values.Count; i++)
        {
            var index = target.IndexOf(values[i]);
            if (index < 0) target.Insert(i, values[i]); else if (index != i) target.Move(index, i);
        }
    }
    private GradeNode Group(string key, int depth, string title, string detail)
    {
        if (!_nodes.TryGetValue(key, out var node)) _nodes[key] = node = new(key, depth);
        node.SetGroup(title, detail); return node;
    }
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
    private void RefreshTree()
    {
        VisibleNodes.Clear();
        void Add(GradeNode node) { VisibleNodes.Add(node); if (node.IsExpanded) foreach (var child in node.Children) Add(child); }
        foreach (var root in _roots) Add(root);
    }
    private void ToggleEnabled(GradeNode node)
    {
        if (_refreshing || Settings is null) return;
        if (node.IsEnabled) { if (!Settings.EnabledMetricKeys.Contains(node.Key)) Settings.EnabledMetricKeys.Add(node.Key); }
        else while (Settings.EnabledMetricKeys.Remove(node.Key)) { }
    }
    private void AddRule(QualificationGroup group)
    {
        if (!HasStation || (group == QualificationGroup.Liv ? Liv : Osa).AvailableMetrics.Count == 0) return;
        Settings!.Rules.Add(new() { Group = group });
    }
    private void RemoveRule(QualificationRule rule) => Settings?.Rules.Remove(rule);
    private void Validate()
    {
        try { ErrorMessage = Station is null ? "" : QualificationService.Validate(Station).FirstOrDefault() ?? ""; }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }
    private void Edited()
    {
        if (_refreshing) return; Validate(); RefreshState();
        if (Station is not null) _context.NotifyStationConfigurationChanged(Station.Id);
    }
    private void RefreshState()
    {
        foreach (var name in new[] { nameof(HasStation), nameof(PropertySummary), nameof(HasError) }) RaisePropertyChanged(name);
        Liv.Refresh(); Osa.Refresh(); EnableAllCommand.NotifyCanExecuteChanged(); DisableAllCommand.NotifyCanExecuteChanged();
    }
    [RelayCommand] private void ToggleNode(GradeNode? node) { if (node?.IsGroup == true) { node.Toggle(); RefreshTree(); } }
    [RelayCommand(CanExecute = nameof(HasStation))] private void EnableAll() => SetAll(true);
    [RelayCommand(CanExecute = nameof(HasStation))] private void DisableAll() => SetAll(false);
    private void SetAll(bool enabled)
    {
        if (Settings is null) return; _refreshing = true;
        try { Settings.EnabledMetricKeys.Clear(); if (enabled) foreach (var property in Properties) Settings.EnabledMetricKeys.Add(property.Key); }
        finally { _refreshing = false; }
        RefreshCatalogue(); Edited();
    }
}
