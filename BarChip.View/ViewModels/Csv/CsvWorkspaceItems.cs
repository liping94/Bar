using System.Globalization;
using BarChip.View.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels.Csv;

public sealed record CsvWorkspaceField(string Id, string Label, string GroupLabel, string Prefix, string Unit,
    string Kind, string Detail, string Condition)
{
    public string QualifiedLabel => string.IsNullOrEmpty(GroupLabel) ? Label : $"{GroupLabel} · {Label}";
    public string CatalogLabel { get; init; } = Label;
    public string Glyph => Kind switch { "result" => "↗", "condition" => "≋", _ => "◇" };
}

public sealed class CsvWorkspaceFieldGroup(string label, string prefix, IReadOnlyList<CsvWorkspaceField> fields,
    IReadOnlyList<CsvWorkspaceFieldGroup> pointGroups, string condition, bool expanded, Action<bool>? onExpanded) : BindableBase
{
    public string Label { get; } = label;
    public string Prefix { get; } = prefix;
    public IReadOnlyList<CsvWorkspaceField> Fields { get; } = fields;
    public IReadOnlyList<CsvWorkspaceFieldGroup> PointGroups { get; } = pointGroups;
    public string Condition { get; } = condition;
    public int Count => Fields.Count + PointGroups.Sum(point => point.Count);
    public bool IsExpanded
    {
        get => expanded;
        set
        {
            if (SetProperty(ref expanded, value))
                onExpanded?.Invoke(value);
        }
    }
}

public sealed class CsvWorkspacePreviewSource(int index) : Share.Localization.LocalizedBindableBase
{
    public int Index { get; } = index;
    [Language.LocalizedProperty] public string Name => Language.LangService.Instance.Format("CsvWorkspaceRound", Index + 1);
}

public sealed record CsvWorkspacePreviewCell(string Text, bool IsSelected, bool IsEmpty);
public sealed record CsvWorkspacePreviewRow(IReadOnlyList<CsvWorkspacePreviewCell> Cells);
public sealed record CsvWorkspacePreambleValue(string Label, string Value);
public sealed record CsvWorkspaceFieldDrop(string FieldId, CsvWorkspaceColumn Column);
public sealed record CsvWorkspacePreambleInsertion(CsvWorkspacePreambleRow Row, int Start, int Length);

/// <summary>保留列对象身份，重算预览时不打断右侧文本输入。</summary>
public sealed class CsvWorkspaceColumn(string id, Action<string, string, object> onEdit) : BindableBase
{
    private bool _updating;

    public string Id { get; } = id;
    public string HeaderText { get; private set => SetProperty(ref field, value); } = "";
    public string ValueText { get; private set => SetProperty(ref field, value); } = "";
    public bool IsPlaceholder { get; private set => SetProperty(ref field, value); }
    public bool IsSelected { get; private set => SetProperty(ref field, value); }
    public bool IsHeaderSelected { get; private set => SetProperty(ref field, value); }
    public bool IsValueSelected { get; private set => SetProperty(ref field, value); }

    public string BaseName
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Edit(nameof(BaseName), value);
        }
    } = "";

    public string FieldId
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Edit(nameof(FieldId), value);
        }
    } = "";

    public bool IncludeStationPrefix
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Edit(nameof(IncludeStationPrefix), value);
        }
    }

    public bool IncludePointCondition
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Edit(nameof(IncludePointCondition), value);
        }
    }

    public string HeaderOrder
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Edit(nameof(HeaderOrder), value);
        }
    } = CsvTemplateDefinition.HeaderOrders[0];

    public string HeaderJoiner
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Edit(nameof(HeaderJoiner), value);
        }
    } = "_";

    public string Format
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Edit(nameof(Format), value);
        }
    } = "default";

    public bool CanConfigurePrefix { get; private set => SetProperty(ref field, value); }
    public bool CanConfigureCondition { get; private set => SetProperty(ref field, value); }
    public bool CanConfigureHeader { get; private set => SetProperty(ref field, value); }
    public bool HasNumericFormat { get; private set => SetProperty(ref field, value); }
    public string Prefix { get; private set => SetProperty(ref field, value); } = "";
    public string Detail { get; private set => SetProperty(ref field, value); } = "";
    public string ResolvedHeader { get; private set => SetProperty(ref field, value); } = "";
    public string Error { get; private set => SetProperty(ref field, value); } = "";
    public string JoinerError { get; private set => SetProperty(ref field, value); } = "";
    public string PositionText { get; private set => SetProperty(ref field, value); } = "";

    private void Edit(string property, object value)
    {
        if (!_updating)
            onEdit(Id, property, value);
    }

    internal void Update(CsvTemplateColumn column, CsvTemplateFieldDescriptor? source, string headerText, string valueText,
        string resolvedHeader, int position, int total, string error, string joinerError)
    {
        _updating = true;
        try
        {
            BaseName = column.Header;
            FieldId = column.FieldKey ?? "";
            IncludeStationPrefix = column.IncludeStationPrefix && source?.CanUseStationPrefix == true;
            IncludePointCondition = column.IncludePointCondition && source?.CanUseCondition == true;
            HeaderOrder = column.HeaderOrder;
            HeaderJoiner = column.HeaderJoiner;
            Format = column.Decimals?.ToString(CultureInfo.InvariantCulture) ?? "default";
            CanConfigurePrefix = source?.CanUseStationPrefix == true;
            CanConfigureCondition = source?.CanUseCondition == true;
            CanConfigureHeader = CanConfigurePrefix || CanConfigureCondition;
            HasNumericFormat = source?.IsNumeric == true;
            Prefix = source?.StationPrefix ?? "";
            Detail = source?.SourceLabel ?? "";
            HeaderText = headerText;
            ValueText = valueText;
            ResolvedHeader = resolvedHeader;
            IsPlaceholder = source is null;
            PositionText = $"{position} / {total}";
            Error = error;
            JoinerError = joinerError;
        }
        finally
        {
            _updating = false;
        }
    }

    internal void Select(bool selected, bool header)
    {
        IsSelected = selected;
        IsHeaderSelected = selected && header;
        IsValueSelected = selected && !header;
    }
}

/// <summary>文件开头行的文本和校验结果。</summary>
public sealed class CsvWorkspacePreambleRow(string id, Action<string, string, string> onEdit) : BindableBase
{
    private bool _updating;

    public string Id { get; } = id;
    public string Label
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && !_updating)
                onEdit(Id, nameof(Label), value);
        }
    } = "";

    public string Value
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && !_updating)
                onEdit(Id, nameof(Value), value);
        }
    } = "";
    public string Error { get; private set => SetProperty(ref field, value); } = "";

    internal void Update(CsvTemplatePreambleRow row, string error)
    {
        _updating = true;
        try
        {
            Label = row.Label;
            Value = row.Value;
            Error = error;
        }
        finally
        {
            _updating = false;
        }
    }
}
