using System.Collections.ObjectModel;
using System.Globalization;
using BarChip.Language;
using BarChip.View.Models;
using BarChip.View.ViewModels.Csv;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel
{
    private const int ColumnLimit = 4096;
    private const int PreambleLimit = 200;
    private readonly Dictionary<string, bool> _catalogExpansion = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, CsvTemplateFieldDescriptor> _fields =
        new Dictionary<string, CsvTemplateFieldDescriptor>(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, CsvTemplateFieldDescriptor> _previewFields =
        new Dictionary<string, CsvTemplateFieldDescriptor>(StringComparer.Ordinal);
    private string? _selectedColumnId;
    private string? _selectedPreambleId;
    private bool _headerSelected = true;
    private bool _refreshingFieldChoices;

    public string TemplateName
    {
        get => _definition.Name;
        set => Change(definition => definition.Name = value, nameof(TemplateName));
    }

    public string TemplateNameError { get; private set => SetProperty(ref field, value); } = "";

    public IReadOnlyList<CsvEditorOptionViewModel> FieldFilters { get; } =
    [
        new("all", "UiAll"),
        new("condition", "CsvWorkspaceFilterCondition"),
        new("result", "CsvWorkspaceFilterResult")
    ];

    public string SearchText
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RefreshCatalog();
        }
    } = "";

    public string SelectedFieldFilter
    {
        get;
        set
        {
            if (!FieldFilters.Any(option => option.Value == value) || !SetProperty(ref field, value))
                return;
            RefreshCatalog();
        }
    } = "all";

    public IReadOnlyList<CsvWorkspaceFieldGroup> CatalogGroups { get; private set => SetProperty(ref field, value); } = [];
    public string FieldCountText => LangService.Instance.Format("CsvWorkspaceFieldCount", CatalogGroups.Sum(group => group.Count));
    public bool HasNoFields => CatalogGroups.Count == 0;
    public ObservableCollection<CsvWorkspaceColumn> Columns { get; } = [];
    public string ColumnCountText => LangService.Instance.Format("CsvWorkspaceColumnCount", Columns.Count);
    public CsvWorkspaceColumn? SelectedColumn { get; private set => SetProperty(ref field, value); }
    public bool HasColumnSelection => SelectedColumn is not null;
    public bool HasConditionHeader => Columns.Any(column => column.IncludePointCondition);
    public IReadOnlyList<CsvWorkspaceField> BindingFields { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<CsvWorkspaceField> PreambleFields { get; private set => SetProperty(ref field, value); } = [];

    public static IReadOnlyList<CsvEditorOptionViewModel> HeaderOrderChoices { get; } =
    [
        new("prefix name condition", "CsvHeaderOrderPrefixNameCondition"),
        new("prefix condition name", "CsvHeaderOrderPrefixConditionName"),
        new("name prefix condition", "CsvHeaderOrderNamePrefixCondition"),
        new("name condition prefix", "CsvHeaderOrderNameConditionPrefix"),
        new("condition prefix name", "CsvHeaderOrderConditionPrefixName"),
        new("condition name prefix", "CsvHeaderOrderConditionNamePrefix")
    ];

    public static IReadOnlyList<CsvEditorOptionViewModel> NumberFormats { get; } =
    [
        new("default", "CsvWorkspaceDefaultPrecision"),
        .. Enumerable.Range(0, 13).Select(value => new CsvEditorOptionViewModel(value.ToString(CultureInfo.InvariantCulture), ""))
    ];

    public static IReadOnlyList<CsvEditorOptionViewModel> DelimiterChoices { get; } =
    [
        new(",", "UiComma"),
        new(";", "UiSemicolon"),
        new("\t", "Tab")
    ];

    public string Delimiter
    {
        get => _definition.Delimiter;
        set
        {
            if (DelimiterChoices.Any(option => option.Value == value))
                Change(definition => definition.Delimiter = value);
        }
    }

    private void RefreshFieldChoices()
    {
        _fields = _definition.GetFields().ToDictionary(field => field.Key, StringComparer.Ordinal);
        var fields = _fields.Values.Where(field => _catalog.IsStationAvailable(field.StationId)).Select(ToWorkspaceField).ToArray();
        var previousPreamble = SelectedPreambleField?.Id;
        _refreshingFieldChoices = true;
        try
        {
            BindingFields =
            [
                new("", Label("CsvWorkspaceBindingPlaceholder"), "", "", "", "basic", "", ""),
                .. fields
            ];
            PreambleFields = fields.Where(field => _fields[field.Id].CanUseInPreamble).ToArray();
            SelectedPreambleField = PreambleFields.FirstOrDefault(field => field.Id == previousPreamble)
                ?? PreambleFields.FirstOrDefault();
            // An ItemsSource refresh can clear a WPF ComboBox selection transiently.
            // Model binding identities are restored by the subsequent column refresh.
        }
        finally
        {
            _refreshingFieldChoices = false;
        }
        RefreshCatalog();
    }

    private static CsvWorkspaceField ToWorkspaceField(CsvTemplateFieldDescriptor field)
    {
        var kind = field.Kind switch
        {
            CsvTemplateFieldKind.Result => "result",
            CsvTemplateFieldKind.Condition => "condition",
            _ => "basic"
        };
        var pointPrefix = field.CatalogPoint?.Name + " · ";
        return new(field.Key, field.Label, field.GroupLabel, field.StationPrefix, field.Unit,
            kind, field.SourceLabel, field.ConditionLabel)
        {
            CatalogLabel = field.CatalogPoint is not null && field.Label.StartsWith(pointPrefix, StringComparison.Ordinal)
                ? field.Label[pointPrefix.Length..]
                : field.Label
        };
    }

    private void RefreshCatalog()
    {
        var query = SearchText.Trim();
        var filtering = query.Length > 0 || SelectedFieldFilter != "all";
        var available = _fields.Values.Where(field => _catalog.IsStationAvailable(field.StationId)).ToArray();
        var firstStation = available.FirstOrDefault(field => field.StationId is not null)?.GroupKey;
        var visible = available.GroupBy(field => field.GroupKey)
            .Select(group =>
            {
                var fields = group.Select(field =>
                    {
                        var source = _previewFields.GetValueOrDefault(field.Key) ?? field;
                        return (Field: ToWorkspaceField(source), Point: source.CatalogPoint);
                    })
                    .Where(item => (SelectedFieldFilter == "all" || SelectedFieldFilter == item.Field.Kind)
                        && MatchesField(item.Field, query)).ToArray();
                return (group.Key, Group: group.First(), Fields: fields);
            })
            .Where(group => group.Fields.Length > 0);

        CatalogGroups = visible.Select(group =>
        {
            var directFields = group.Fields.Where(item => item.Point is null).Select(item => item.Field).ToArray();
            // 使用工位及测点稳定身份保留展开状态。重名测点和条件变动均不会合并分支。
            var pointGroups = group.Fields.Where(item => item.Point is not null)
                .GroupBy(item => item.Point!.Key, StringComparer.Ordinal)
                .Select(branch =>
                {
                    var point = branch.First().Point!;
                    return CreateGroup(group.Key + "|" + point.Key, point.Name, "",
                        branch.Select(item => item.Field).ToArray(), [], point.ConditionLabel);
                }).ToArray();
            return CreateGroup(group.Key, group.Group.GroupLabel, group.Group.StationPrefix,
                directFields, pointGroups, "", group.Key == firstStation);
        }).ToArray();
        RaisePropertyChanged(nameof(FieldCountText));
        RaisePropertyChanged(nameof(HasNoFields));

        CsvWorkspaceFieldGroup CreateGroup(string key, string name, string prefix,
            IReadOnlyList<CsvWorkspaceField> fields, IReadOnlyList<CsvWorkspaceFieldGroup> pointGroups,
            string condition, bool expandByDefault = false) => new(name, prefix, fields, pointGroups, condition,
                filtering || _catalogExpansion.GetValueOrDefault(key, expandByDefault),
                filtering ? null : expanded => _catalogExpansion[key] = expanded);
    }

    private static bool MatchesField(CsvWorkspaceField field, string query) => query.Length == 0
        || new[] { field.Label, field.GroupLabel, field.Prefix, field.Unit, field.Detail, field.Id, field.Condition }
            .Any(value => value.Contains(query, StringComparison.CurrentCultureIgnoreCase));

    private void RefreshColumnRows(IReadOnlyList<CsvTemplateIssue> issues)
    {
        var issuesById = issues.ToLookup(issue => issue.Id, StringComparer.Ordinal);
        var existing = Columns.ToDictionary(column => column.Id, StringComparer.Ordinal);
        var rows = new List<CsvWorkspaceColumn>();
        foreach (var (column, index) in _definition.Columns.Select((column, index) => (column, index)))
        {
            var item = existing.GetValueOrDefault(column.Id) ?? new(column.Id, EditColumn);
            var source = column.FieldKey is { } id ? _fields.GetValueOrDefault(id) : null;
            var previewSource = column.FieldKey is { } previewId ? _previewFields.GetValueOrDefault(previewId) : null;
            var severe = issuesById[column.Id].FirstOrDefault(issue => issue.Target is "field" or "header" or "precision");
            var joiner = issuesById[column.Id].FirstOrDefault(issue => issue.Target == "joiner");
            var header = DesignHeader(column, source);
            var value = source is null ? Label("CsvWorkspaceBindingPlaceholder") : "{{" + source.Label + "}}";
            item.Update(column, source, header, value, _definition.PreviewHeader(column, previewSource),
                index + 1, _definition.Columns.Count, severe?.Message ?? "", joiner?.Message ?? "");
            rows.Add(item);
        }

        Reconcile(Columns, rows);
        if (!Columns.Any(column => column.Id == _selectedColumnId))
        {
            _selectedColumnId = _definition.Columns.FirstOrDefault(column => column.FieldKey is { } key
                && _fields.GetValueOrDefault(key)?.Binding.Path == "CenterWavelength")?.Id ?? Columns.FirstOrDefault()?.Id;
            _headerSelected = true;
        }
        ApplySelection();
        RaisePropertyChanged(nameof(ColumnCountText));
        RaisePropertyChanged(nameof(HasConditionHeader));
    }

    private static string DesignHeader(CsvTemplateColumn column, CsvTemplateFieldDescriptor? source)
    {
        var parts = column.HeaderOrder.Split(' ').Select(part => part switch
        {
            "prefix" when column.IncludeStationPrefix => source?.StationPrefix ?? "",
            "condition" when column.IncludePointCondition && source?.CanUseCondition == true => Label("CsvWorkspaceConditionToken"),
            "name" => column.Header,
            _ => ""
        }).Where(part => part.Length > 0);
        var header = string.Join(column.HeaderJoiner, parts);
        return header.Length > 0 ? header : Label("CsvWorkspaceBaseNamePlaceholder");
    }

    private void EditColumn(string id, string property, object value)
    {
        if (_refreshingFieldChoices || !CanEdit)
            return;
        var column = _definition.Columns.FirstOrDefault(item => item.Id == id);
        if (column is null)
            return;

        switch (property)
        {
            case nameof(CsvWorkspaceColumn.FieldId):
                BindColumn(id, value as string);
                break;
            case nameof(CsvWorkspaceColumn.BaseName):
                Change(_ => column.Header = (string)value, $"column:{id}:name");
                break;
            case nameof(CsvWorkspaceColumn.HeaderJoiner):
                Change(_ => column.HeaderJoiner = (string)value, $"column:{id}:joiner");
                break;
            case nameof(CsvWorkspaceColumn.IncludeStationPrefix):
                Change(_ => column.IncludeStationPrefix = (bool)value);
                break;
            case nameof(CsvWorkspaceColumn.IncludePointCondition):
                Change(_ => column.IncludePointCondition = (bool)value);
                break;
            case nameof(CsvWorkspaceColumn.HeaderOrder) when value is string order && CsvTemplateDefinition.HeaderOrders.Contains(order):
                Change(_ => column.HeaderOrder = order);
                break;
            case nameof(CsvWorkspaceColumn.Format):
                Change(_ => column.Decimals = int.TryParse(value as string, NumberStyles.None, CultureInfo.InvariantCulture,
                    out var decimals) ? decimals : null);
                break;
        }
    }

    private void BindColumn(string id, string? fieldKey)
    {
        var column = _definition.Columns.FirstOrDefault(item => item.Id == id);
        var key = string.IsNullOrWhiteSpace(fieldKey) ? null : fieldKey;
        if (column is null || column.FieldKey == key || key is not null && !_fields.ContainsKey(key))
            return;
        var previous = column.FieldKey is { } oldKey ? _fields.GetValueOrDefault(oldKey) : null;
        var selected = key is null ? null : _fields.GetValueOrDefault(key);
        var defaults = _definition.CreateColumn(key);
        Change(_ =>
        {
            if (selected is not null && (string.IsNullOrWhiteSpace(column.Header)
                || column.Header == (previous?.DefaultHeader ?? Label("CsvWorkbenchNewColumn"))))
                column.Header = defaults.Header;
            column.IncludeStationPrefix = defaults.IncludeStationPrefix
                && (previous?.CanUseStationPrefix != true || column.IncludeStationPrefix);
            column.IncludePointCondition = defaults.IncludePointCondition
                && (previous?.CanUseCondition != true || column.IncludePointCondition);
            column.FieldKey = key;
            column.Decimals = defaults.Decimals;
        });
    }

    private bool CanAddColumn() => CanEdit && Columns.Count < ColumnLimit;

    [RelayCommand(CanExecute = nameof(CanAddColumn))]
    private void AddColumn() => AddColumnForField(null);

    [RelayCommand]
    private void AddField(string fieldId)
    {
        if (fieldId is not null && _fields.ContainsKey(fieldId))
            AddColumnForField(fieldId);
    }

    private void AddColumnForField(string? fieldId)
    {
        if (!CanAddColumn())
            return;
        var column = _definition.CreateColumn(fieldId);
        _selectedColumnId = column.Id;
        _headerSelected = fieldId is null;
        Change(definition => definition.Columns.Add(column));
    }

    [RelayCommand]
    private void DropField(CsvWorkspaceFieldDrop? request)
    {
        if (!CanEdit || request is null || !_fields.ContainsKey(request.FieldId) || !Columns.Contains(request.Column))
            return;
        SelectValue(request.Column);
        BindColumn(request.Column.Id, request.FieldId);
    }

    [RelayCommand]
    private void SelectHeader(CsvWorkspaceColumn? column) => SelectColumn(column, header: true);

    [RelayCommand]
    private void SelectValue(CsvWorkspaceColumn? column) => SelectColumn(column, header: false);

    private void SelectColumn(CsvWorkspaceColumn? column, bool header)
    {
        if (column is null || !Columns.Contains(column))
            return;
        EndEdit();
        _selectedColumnId = column.Id;
        _headerSelected = header;
        ApplySelection();
        RefreshPreviewRows();
    }

    private void ApplySelection()
    {
        SelectedColumn = Columns.FirstOrDefault(column => column.Id == _selectedColumnId);
        foreach (var column in Columns)
            column.Select(ReferenceEquals(column, SelectedColumn), _headerSelected);
        RaisePropertyChanged(nameof(HasColumnSelection));
        NotifySelectionCommands();
    }

    private int SelectedColumnIndex => _definition.Columns.FindIndex(column => column.Id == _selectedColumnId);
    private bool CanMoveLeft() => CanEdit && SelectedColumnIndex > 0;
    private bool CanMoveRight() => CanEdit && SelectedColumnIndex >= 0 && SelectedColumnIndex + 1 < Columns.Count;
    private bool CanRemoveColumn() => CanEdit && Columns.Count > 1 && SelectedColumnIndex >= 0;

    [RelayCommand(CanExecute = nameof(CanMoveLeft))]
    private void MoveLeft() => MoveColumn(-1);

    [RelayCommand(CanExecute = nameof(CanMoveRight))]
    private void MoveRight() => MoveColumn(1);

    private void MoveColumn(int direction)
    {
        var index = SelectedColumnIndex;
        var target = index + direction;
        if (!CanEdit || index < 0 || target < 0 || target >= _definition.Columns.Count)
            return;
        Change(definition => (definition.Columns[index], definition.Columns[target]) =
            (definition.Columns[target], definition.Columns[index]));
    }

    [RelayCommand(CanExecute = nameof(CanRemoveColumn))]
    private void RemoveColumn()
    {
        if (!CanRemoveColumn())
            return;
        var index = SelectedColumnIndex;
        Change(definition =>
        {
            definition.Columns.RemoveAt(index);
            _selectedColumnId = definition.Columns[Math.Min(index, definition.Columns.Count - 1)].Id;
        });
    }

    private void NotifySelectionCommands()
    {
        MoveLeftCommand.NotifyCanExecuteChanged();
        MoveRightCommand.NotifyCanExecuteChanged();
        RemoveColumnCommand.NotifyCanExecuteChanged();
        AddColumnCommand.NotifyCanExecuteChanged();
        AddPreambleRowCommand.NotifyCanExecuteChanged();
        InsertPreambleFieldCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Only move changed items so input focus and horizontal scroll remain stable.</summary>
    private static void Reconcile<T>(ObservableCollection<T> current, IReadOnlyList<T> next)
    {
        var retained = next.ToHashSet();
        for (var index = current.Count - 1; index >= 0; index--)
            if (!retained.Contains(current[index]))
                current.RemoveAt(index);
        for (var index = 0; index < next.Count; index++)
        {
            var existingIndex = current.IndexOf(next[index]);
            if (existingIndex < 0)
                current.Insert(index, next[index]);
            else if (existingIndex != index)
                current.Move(existingIndex, index);
        }
    }
}
