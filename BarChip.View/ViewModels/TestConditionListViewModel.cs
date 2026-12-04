using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Uc;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed partial class TestConditionListViewModel<T>(string kind, Func<T, T> duplicate,
    Func<T, int> pointCount, Action<T?> loadCondition, Action changed)
    : BindableBase where T : TestConditionConfiguration, new()
{
    private readonly ConditionalWeakTable<ObservableCollection<T>, Selection> _selections = new();
    private ObservableCollection<T>? _conditions;
    public ObservableCollection<TestConditionTab<T>> Items { get; } = [];
    public bool HasSelection => Selected is not null;
    public bool CanAdd => _conditions is not null;
    public bool IsRenaming { get; private set => SetProperty(ref field, value); }
    public string RenameText { get; set => SetProperty(ref field, value); } = "";

    public TestConditionTab<T>? Selected
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            CancelRename();
            if (_conditions is { } conditions)
                _selections.GetOrCreateValue(conditions).Condition = value?.Settings;
            RaisePropertyChanged(nameof(HasSelection));
            loadCondition(value?.Settings);
        }
    }

    internal void Load(ObservableCollection<T>? conditions)
    {
        if (ReferenceEquals(_conditions, conditions)) return;
        // 切换工位时清除页签，保留原工位选中的条件对象。
        _conditions = null;
        Selected = null;
        Items.Clear();
        _conditions = conditions;
        if (conditions is not null)
        {
            foreach (var condition in conditions) Items.Add(new(condition, TabTitle(condition, Items.Count)));
            var selected = _selections.GetOrCreateValue(conditions).Condition;
            Selected = Items.FirstOrDefault(tab => ReferenceEquals(tab.Settings, selected)) ?? Items.FirstOrDefault();
        }
        RaisePropertyChanged(nameof(CanAdd));
        RefreshMoveCommands();
    }

    [RelayCommand]
    private void Add() => Insert(new());

    [RelayCommand]
    private void Duplicate()
    {
        if (Selected is not { } tab) return;
        var copy = duplicate(tab.Settings);
        copy.Name = null;
        Insert(copy);
    }

    private void Insert(T condition)
    {
        if (_conditions is null) return;
        var tab = new TestConditionTab<T>(condition, TabTitle(condition, Items.Count));
        _conditions.Add(condition);
        Items.Add(tab);
        Selected = tab;
        RefreshMoveCommands();
        changed();
    }

    [RelayCommand]
    private void StartRename()
    {
        if (IsRenaming || Selected is not { } tab) return;
        RenameText = tab.Title;
        IsRenaming = true;
    }

    [RelayCommand]
    private void ApplyRename()
    {
        if (!IsRenaming || Selected is not { } tab) return;
        var text = RenameText.Trim();
        CancelRename();
        if (text == tab.Title) return;

        // 留空恢复自动编号。自定义名称随条件保存，调整顺序时仍跟随原条件。
        var name = text.Length == 0 ? null : text;
        if (tab.Settings.Name == name) return;
        tab.Settings.Name = name;
        tab.Title = TabTitle(tab.Settings, Items.IndexOf(tab));
        changed();
    }

    [RelayCommand]
    internal void CancelRename() => IsRenaming = false;

    private bool CanMoveUp(TestConditionTab<T> tab) => Items.IndexOf(tab) > 0;

    private bool CanMoveDown(TestConditionTab<T> tab)
    {
        var index = Items.IndexOf(tab);
        return index >= 0 && index < Items.Count - 1;
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp(TestConditionTab<T> tab) => Move(tab, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown(TestConditionTab<T> tab) => Move(tab, 1);

    private void Move(TestConditionTab<T> tab, int offset)
    {
        if (_conditions is null) return;
        var index = Items.IndexOf(tab);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= Items.Count) return;
        CancelRename();
        _conditions.Move(index, target);
        Items.Move(index, target);
        Selected = tab;
        RefreshTabTitles();
        changed();
    }

    [RelayCommand]
    private void Delete()
    {
        if (_conditions is not { } conditions || Selected is not { } tab) return;
        var lang = LangService.Instance;
        Growl.Ask(new GrowlInfo
        {
            Token = GrowlHost.Token,
            Message = lang.Format("TestConditionDeletePrompt", tab.Title, pointCount(tab.Settings)),
            ConfirmStr = lang.GetValue("CsvTemplateDelete"),
            CancelStr = lang.GetValue("DbCancel"),
            ActionBeforeClose = confirmed =>
            {
                if (!confirmed || !ReferenceEquals(_conditions, conditions)) return true;
                var index = Items.IndexOf(tab);
                if (index < 0) return true;
                var wasSelected = Selected == tab;
                conditions.RemoveAt(index);
                Items.RemoveAt(index);
                if (wasSelected) Selected = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
                RefreshTabTitles();
                changed();
                return true;
            }
        });
    }

    private string TabTitle(T condition, int position) =>
        string.IsNullOrWhiteSpace(condition.Name) ? $"{kind} {position + 1}" : condition.Name;

    private void RefreshTabTitles()
    {
        for (var position = 0; position < Items.Count; position++)
            Items[position].Title = TabTitle(Items[position].Settings, position);
        RefreshMoveCommands();
    }

    private void RefreshMoveCommands()
    {
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
    }

    private sealed class Selection
    {
        public T? Condition { get; set; }
    }
}

public sealed class TestConditionTab<T>(T settings, string title) : BindableBase where T : class
{
    internal T Settings { get; } = settings;
    public string Title { get; internal set => SetProperty(ref field, value); } = title;
}
