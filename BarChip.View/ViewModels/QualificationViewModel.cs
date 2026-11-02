using BarChip.View.Services.Evaluation;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using BarChip.View.Conditions;
using BarChip.View.ViewModels.Evaluation;
using CommunityToolkit.Mvvm.Input;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>所有测量属性共用一个判断列表，左侧目录只负责查找和启用属性。</summary>
public partial class QualificationViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    private readonly Dictionary<string, GradeNodeViewModel> _nodes = new();
    private readonly List<GradeNodeViewModel> _roots = new();
    private PointSourceObserver? _observer;
    private bool _refreshing;

    public QualificationViewModel(AppContext context) : base(context) => _context = context;
    public Qualification? Settings { get; private set => SetProperty(ref field, value); }
    public ObservableCollection<GradeNodeViewModel> Properties { get; } = new();
    public ObservableCollection<GradeNodeViewModel> VisibleNodes { get; } = new();
    public ObservableCollection<QualificationRuleEditorViewModel> Rules { get; } = new();
    public ObservableCollection<GradeNodeViewModel> AvailableMetrics { get; } = new();
    public bool IsEmpty => Rules.Count == 0;
    [Language.LocalizedProperty] public string Summary => Language.LangService.Instance.Format("UiEvaluationEnabled01Rows", Rules.Count(r => r.IsEnabled), Rules.Count);
    public bool HasStation => Station is not null;
    [Language.LocalizedProperty] public string PropertySummary => Language.LangService.Instance.Format("Ui0Properties1Enabled", Properties.Count, Properties.Count(p => p.IsEnabled));
    public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
    public bool HasError => ErrorMessage.Length > 0;

    protected override void OnStationChanged(StationCondition? station)
    {
        Detach();
        foreach (var rule in Rules) rule.Dispose();
        Rules.Clear(); AvailableMetrics.Clear(); _nodes.Clear(); _roots.Clear(); Properties.Clear(); VisibleNodes.Clear();
        Settings = station?.Qualification;
        if (Settings is not null)
        {
            Settings.Normalize();
            Settings.Rules.CollectionChanged += OnRulesChanged;
            Settings.EnabledMetricKeys.CollectionChanged += OnEnabledChanged;
            SynchronizeRules();
            _observer = new(station!, () => { RefreshCatalogue(); Edited(); });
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
        _observer?.Dispose(); _observer = null;
    }

    private void OnEnabledChanged(object? sender, NotifyCollectionChangedEventArgs e)
    { if (!_refreshing) { RefreshCatalogue(); Edited(); } }
    private void OnRulesChanged(object? sender, NotifyCollectionChangedEventArgs e) { SynchronizeRules(); Edited(); }

    private void SynchronizeRules()
    {
        if (Settings is null) return;
        foreach (var removed in Rules.Where(r => !Settings.Rules.Contains(r.Model)).ToArray())
        { Rules.Remove(removed); removed.Dispose(); }
        for (var i = 0; i < Settings.Rules.Count; i++)
        {
            var model = Settings.Rules[i];
            var editor = Rules.FirstOrDefault(r => ReferenceEquals(r.Model, model));
            if (editor is null)
                Rules.Insert(i, new(model, AvailableMetrics, Edited, RemoveRule));
            else if (Rules.IndexOf(editor) != i) Rules.Move(Rules.IndexOf(editor), i);
        }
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

    private GradeNodeViewModel Group(string key, int depth, string title, string detail)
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
            foreach (var node in _nodes.Values) node.Children.Clear();
            _roots.Clear(); Properties.Clear();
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
                parent.Children.Add(leaf); Properties.Add(leaf);
            }
            if (HasStation)
                foreach (var group in StationMeasurementCatalogue.Groups().Where(g => !_roots.Any(n => n.Key == "group:" + g.Id)))
                    _roots.Add(Group("group:" + group.Id, 0, group.Name, Language.LangService.Instance.GetValue("UiNoMeasurementPointsConfigured")));
            Sync(AvailableMetrics, Properties.Where(p => p.IsEnabled).ToArray());
            foreach (var rule in Rules) rule.Refresh();
            RefreshTree(); Validate();
        }
        catch (Exception ex)
        {
            AvailableMetrics.Clear();
            Properties.Clear(); VisibleNodes.Clear();
            foreach (var rule in Rules) rule.Refresh();
            ErrorMessage = ex.Message;
        }
        finally { _refreshing = false; RefreshState(); }
    }

    private void RefreshTree()
    {
        VisibleNodes.Clear();
        void Add(GradeNodeViewModel node) { VisibleNodes.Add(node); if (node.IsExpanded) foreach (var child in node.Children) Add(child); }
        foreach (var root in _roots) Add(root);
    }
    private void ToggleEnabled(GradeNodeViewModel node)
    {
        if (_refreshing || Settings is null) return;
        if (node.IsEnabled) { if (!Settings.EnabledMetricKeys.Contains(node.Key)) Settings.EnabledMetricKeys.Add(node.Key); }
        else while (Settings.EnabledMetricKeys.Remove(node.Key)) { }
    }
    /// <summary>直接添加判断行，行内可以选择任意已启用的属性。</summary>
    [RelayCommand(CanExecute = nameof(HasStation))]
    private void AddRule() => Settings?.Rules.Add(new());

    private void RemoveRule(QualificationRule rule) => Settings?.Rules.Remove(rule);
    private void Validate()
    {
        try { ErrorMessage = Station is null ? "" : QualificationService.Validate(Station).FirstOrDefault() ?? ""; }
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
        foreach (var name in new[] { nameof(HasStation), nameof(PropertySummary), nameof(HasError), nameof(IsEmpty), nameof(Summary) }) RaisePropertyChanged(name);
        AddRuleCommand.NotifyCanExecuteChanged();
        EnableAllCommand.NotifyCanExecuteChanged(); DisableAllCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand] private void ToggleNode(GradeNodeViewModel? node)
    {
        if (node?.IsGroup != true) return;
        node.Toggle(); RefreshTree();
    }
    [RelayCommand(CanExecute = nameof(HasStation))] private void EnableAll() => SetAll(true);
    [RelayCommand(CanExecute = nameof(HasStation))] private void DisableAll() => SetAll(false);
    private void SetAll(bool enabled)
    {
        if (Settings is null) return;
        _refreshing = true;
        try { Settings.EnabledMetricKeys.Clear(); if (enabled) foreach (var property in Properties) Settings.EnabledMetricKeys.Add(property.Key); }
        finally { _refreshing = false; }
        RefreshCatalogue(); Edited();
    }
}
