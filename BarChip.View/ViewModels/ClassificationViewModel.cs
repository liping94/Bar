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
    public ClassificationViewModel(AppContext context) : base(context) => _context = context;
    private readonly Dictionary<string, GradeNode> _nodes = new();
    private readonly List<GradeNode> _roots = new();
    private readonly List<ConditionBaseItem> _observedPoints = new();
    private ObservableCollection<ConditionBaseItem>? _pointSource;
    private bool _refreshing;
    private ClassificationGrade? _colorTarget;
    public Classification? Settings { get; private set => SetProperty(ref field, value); }
    public ObservableCollection<GradeNode> GradeProperties { get; } = new();
    public ObservableCollection<GradeNode> VisibleGradeNodes { get; } = new();
    public ObservableCollection<GradeNode> AvailableMetrics { get; } = new();
    public ObservableCollection<ClassificationRuleEditor> Rules { get; } = new();
    public bool HasStation => Station is not null;
    public bool HasRules => Rules.Count > 0;
    public string SourceSummary => $"来自当前工位光谱测试配置 · {_pointSource?.Count ?? 0} 个点";
    public string PropertySummary => $"{GradeProperties.Count} 项属性 · 已启用 {AvailableMetrics.Count} 项";
    public string SyncSummary => AvailableMetrics.Count > 0 ? $"判断项已同步 {AvailableMetrics.Count} 个启用属性" : "请在左侧启用需要分档的属性";
    public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
    public bool HasError => ErrorMessage.Length > 0;
    public bool IsColorPickerOpen { get; set => SetProperty(ref field, value); }
    public Brush ColorDraft { get; set => SetProperty(ref field, value); } = Brushes.Transparent;

    protected override void OnStationChanged(StationCondition? station)
    {
        Detach(); _nodes.Clear(); _roots.Clear(); GradeProperties.Clear(); AvailableMetrics.Clear(); VisibleGradeNodes.Clear();
        foreach (var rule in Rules) rule.Dispose(); Rules.Clear(); IsColorPickerOpen = false;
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
    private ClassificationRuleEditor CreateRule(ClassificationRule model) => new(model, () => AvailableMetrics, Edited);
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
    private void OnConfigurationChanged(object? sender, PropertyChangedEventArgs e) => Edited();
    private void OnEnabledChanged(object? sender, NotifyCollectionChangedEventArgs e) { if (!_refreshing) { RefreshCatalogue(); Edited(); } }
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
    private GradeNode Group(string key, int depth, string title, string detail)
    {
        if (!_nodes.TryGetValue(key, out var node))
            _nodes[key] = node = new(key, depth) { IsExpanded = key != "group:scalar" || _pointSource?.Count is not > 0 };
        node.SetGroup(title, detail); return node;
    }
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
    private void RefreshTree()
    {
        VisibleGradeNodes.Clear();
        void Add(GradeNode node) { VisibleGradeNodes.Add(node); if (node.IsExpanded) foreach (var child in node.Children) Add(child); }
        foreach (var node in _roots) Add(node);
    }
    private void ToggleEnabled(GradeNode node)
    {
        if (_refreshing || Settings is null) return;
        if (node.IsEnabled) { if (!Settings.EnabledMetricKeys.Contains(node.Key)) Settings.EnabledMetricKeys.Add(node.Key); }
        else while (Settings.EnabledMetricKeys.Remove(node.Key)) { }
    }
    private void Validate()
    {
        try { ErrorMessage = Station is null ? "" : ClassificationService.Validate(Station).FirstOrDefault() ?? ""; }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }
    private void Edited()
    {
        if (_refreshing) return;
        Validate(); RefreshState();
        if (Station is not null) _context.NotifyStationConfigurationChanged(Station.Id);
    }
    private void RefreshState()
    {
        foreach (var name in new[] { nameof(HasStation), nameof(HasRules), nameof(SourceSummary), nameof(PropertySummary), nameof(SyncSummary), nameof(HasError) }) RaisePropertyChanged(name);
        AddRuleCommand.NotifyCanExecuteChanged(); EnableAllCommand.NotifyCanExecuteChanged(); DisableAllCommand.NotifyCanExecuteChanged();
    }
    private bool CanAdd() => HasStation && AvailableMetrics.Count > 0;
    [RelayCommand(CanExecute = nameof(CanAdd))] private void AddRule() => Settings!.Rules.Add(new());
    [RelayCommand] private void RemoveRule(ClassificationRuleEditor? rule) { if (rule is not null) Settings?.Rules.Remove(rule.Model); }
    [RelayCommand] private void ToggleNode(GradeNode? node) { if (node?.IsGroup == true) { node.Toggle(); RefreshTree(); } }
    [RelayCommand(CanExecute = nameof(HasStation))] private void EnableAll() => SetAll(true);
    [RelayCommand(CanExecute = nameof(HasStation))] private void DisableAll() => SetAll(false);
    private void SetAll(bool enabled)
    {
        if (Settings is null) return;
        _refreshing = true;
        try { Settings.EnabledMetricKeys.Clear(); if (enabled) foreach (var property in GradeProperties) Settings.EnabledMetricKeys.Add(property.Key); }
        finally { _refreshing = false; }
        RefreshCatalogue(); Edited();
    }
    [RelayCommand] private void OpenColorPicker(ClassificationGrade? grade)
    {
        if (grade is null) return;
        _colorTarget = grade;
        try { ColorDraft = new SolidColorBrush((Color)ColorConverter.ConvertFromString(grade.Color)); }
        catch { ColorDraft = new SolidColorBrush(Colors.SlateBlue); }
        IsColorPickerOpen = true;
    }
    [RelayCommand] private void ConfirmColor()
    {
        if (_colorTarget is not null && ColorDraft is SolidColorBrush brush) _colorTarget.Color = brush.Color.ToString();
        CancelColor();
    }
    [RelayCommand] private void CancelColor() { IsColorPickerOpen = false; _colorTarget = null; }
}
