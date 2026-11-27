using System.Collections.ObjectModel;
using System.IO;
using BarChip.Language;
using BarChip.View.Models;
using BarChip.View.ViewModels.Csv;
using CommunityToolkit.Mvvm.Input;
using FileOperation.Csv;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel
{
    private CsvWorkspacePreviewSource _selectedPreviewSource;
    private IReadOnlyList<string> _previewColumnIds = [];

    public IReadOnlyList<CsvWorkspacePreviewSource> PreviewSources { get; }
    public CsvWorkspacePreviewSource SelectedPreviewSource
    {
        get => _selectedPreviewSource;
        set
        {
            if (value is null || !PreviewSources.Contains(value) || !SetProperty(ref _selectedPreviewSource, value))
                return;
            RefreshPreviewSource();
            RefreshEditor();
        }
    }

    private CsvDocumentPreview? Preview { get; set; }
    public string CsvText => Preview?.CsvText ?? "";
    public bool IsEmptyPreview => Preview is null;
    public bool IsTablePreview => !IsCsvPreview;
    public bool IsCsvPreview { get; private set; }
    public bool IsPreviewDataOpen { get; private set => SetProperty(ref field, value); }
    public string PreviewDataJson { get; private set => SetProperty(ref field, value); } = "";
    public string PreviewStatusText { get; private set => SetProperty(ref field, value); } = "";
    public string PreviewContextText { get; private set => SetProperty(ref field, value); } = "";
    public IReadOnlyList<CsvWorkspacePreambleValue> PreviewStationTags { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<CsvWorkspacePreviewCell> PreviewHeaders { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<CsvWorkspacePreviewRow> PreviewRows { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<CsvWorkspacePreambleValue> PreviewPreamble { get; private set => SetProperty(ref field, value); } = [];

    public bool IsPreambleOpen { get; private set => SetProperty(ref field, value); }
    public bool IncludePreamble
    {
        get => _definition.IncludePreamble;
        set => Change(definition => definition.IncludePreamble = value);
    }

    public string PreambleButtonText => IncludePreamble
        ? LangService.Instance.Format("CsvWorkspacePreambleCount", PreambleRows.Count)
        : Label("CsvWorkspacePreamble");
    public ObservableCollection<CsvWorkspacePreambleRow> PreambleRows { get; } = [];
    public CsvWorkspaceField? SelectedPreambleField
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                InsertPreambleFieldCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>预览使用独立的模拟轮次快照，保存始终采用测试计划当前条件。</summary>
    private CsvTemplateDefinition CreatePreviewDefinition()
    {
        var preview = CsvTemplateDefinition.Parse(_definition.Json());
        preview.CaptureSources(_sampleCatalog);
        return preview;
    }

    private void RefreshPreviewSource()
    {
        _sampleCatalog = _catalog.ForSampleRound(SelectedPreviewSource.Index);
        _previewFields = CreatePreviewDefinition().GetFields().ToDictionary(field => field.Key, StringComparer.Ordinal);
        PreviewContextText = LangService.Instance.Format("CsvWorkspacePreviewContext", _sampleCatalog.SampleInfo.BarId,
            _sampleCatalog.SampleChipRecords.Count, _sampleCatalog.SampleStations.Count);
        PreviewStationTags = _sampleCatalog.SampleStations.Select(station =>
        {
            var point = station.Groups.FirstOrDefault(group => !string.IsNullOrWhiteSpace(group.ConditionLabel));
            return new CsvWorkspacePreambleValue(point is null ? "" : $"{station.Label} · {point.Label}", point?.ConditionLabel ?? "");
        }).Where(tag => tag.Value.Length > 0).Take(3).ToArray();
        if (IsPreviewDataOpen)
            RefreshPreviewData();
        RefreshFieldChoices();
    }

    private void RefreshEditor()
    {
        if (!_initialized)
            return;

        var issues = _definition.GetIssues();
        TemplateNameError = issues.FirstOrDefault(issue => issue.Target == "template")?.Message ?? "";
        Error = issues.FirstOrDefault()?.Message ?? "";
        try
        {
            var template = CreatePreviewDefinition().CompileEditorLayout(out _previewColumnIds);
            Preview = template.Columns.Count == 0 ? null : new CsvExport().PreviewDocument(template,
                _sampleCatalog.DocumentSample, _sampleCatalog.SampleRecords());
        }
        catch (Exception ex)
        {
            Error = Translate(ex.Message);
            Preview = null;
        }
        RefreshColumnRows(issues);
        RefreshPreambleRows(issues);
        RefreshPreviewRows();
        RaisePropertyChanged(nameof(TemplateName));
        RaisePropertyChanged(nameof(Delimiter));
        RaisePropertyChanged(nameof(IncludePreamble));
        RaisePropertyChanged(nameof(PreambleButtonText));
        NotifyState();
    }

    private void ClearPreview()
    {
        Preview = null;
        RefreshPreviewRows();
    }

    private void RefreshPreviewRows()
    {
        if (Preview is null)
        {
            PreviewHeaders = [];
            PreviewRows = [];
            PreviewPreamble = [];
            PreviewStatusText = Error;
        }
        else
        {
            var selectedIndex = _previewColumnIds.ToList().IndexOf(_selectedColumnId ?? "");
            var headers = Preview.Rows[Preview.HeaderRowIndex];
            IReadOnlyList<CsvWorkspacePreviewCell> Cells(IReadOnlyList<string> values) =>
                values.Select((value, index) => new CsvWorkspacePreviewCell(value, index == selectedIndex, value.Length == 0)).ToArray();

            PreviewHeaders = Cells(headers);
            PreviewRows = Preview.Rows.Skip(Preview.HeaderRowIndex + 1).Select(row => new CsvWorkspacePreviewRow(Cells(row))).ToArray();
            PreviewPreamble = Preview.Rows.Take(Preview.HeaderRowIndex)
                .Select(row => new CsvWorkspacePreambleValue(row.ElementAtOrDefault(0) ?? "", row.ElementAtOrDefault(1) ?? "")).ToArray();
            var boundColumns = _definition.Columns.Select((column, index) => (column, index))
                .Where(pair => pair.column.FieldKey is not null).Select(pair => pair.index).ToArray();
            var missing = PreviewRows.Sum(row => boundColumns.Count(index => row.Cells.ElementAtOrDefault(index)?.IsEmpty == true));
            var status = new List<string> { LangService.Instance.Format("CsvWorkspacePreviewStatus", PreviewRows.Count) };
            if (missing > 0)
                status.Add(LangService.Instance.Format("CsvWorkspaceMissingCells", missing));
            if (headers.Distinct(StringComparer.Ordinal).Count() != headers.Count)
                status.Add(Label("CsvWorkspaceDuplicateHeaders"));
            PreviewStatusText = string.Join(" · ", status);
        }
        RaisePropertyChanged(nameof(CsvText));
        RaisePropertyChanged(nameof(IsEmptyPreview));
    }

    [RelayCommand]
    private void ShowTablePreview() => SelectPreviewMode(csv: false);

    [RelayCommand]
    private void ShowCsvPreview() => SelectPreviewMode(csv: true);

    private void SelectPreviewMode(bool csv)
    {
        if (IsCsvPreview == csv)
            return;
        IsCsvPreview = csv;
        RaisePropertyChanged(nameof(IsCsvPreview));
        RaisePropertyChanged(nameof(IsTablePreview));
    }

    [RelayCommand]
    private void OpenPreviewData()
    {
        if (!_initialized)
            return;
        RefreshPreviewData();
        IsPreviewDataOpen = true;
    }

    [RelayCommand]
    private void ClosePreviewData() => IsPreviewDataOpen = false;

    private void RefreshPreviewData()
    {
        try
        {
            PreviewDataJson = JsonConvert.SerializeObject(new
            {
                Round = SelectedPreviewSource.Index + 1,
                Bar = _sampleCatalog.SampleInfo,
                Stations = _sampleCatalog.SampleStations,
                Chips = _sampleCatalog.SampleChipRecords
            }, Formatting.Indented);
        }
        catch (JsonException ex)
        {
            PreviewDataJson = "";
            ShowError(Translate(ex.Message));
        }
    }

    [RelayCommand]
    private async Task ExportPreviewDataAsync()
    {
        if (!IsPreviewDataOpen || string.IsNullOrEmpty(PreviewDataJson))
            return;
        var dialog = new SaveFileDialog
        {
            Filter = Label("UiTemplatesJsonJson"),
            FileName = _sampleCatalog.SampleInfo.BarId + "-sample.json"
        };
        try
        {
            if (dialog.ShowDialog() == true)
                await File.WriteAllTextAsync(dialog.FileName, PreviewDataJson);
        }
        catch (Exception ex)
        {
            ShowError(Label("UiExportFailed") + Translate(ex.Message));
        }
    }

    [RelayCommand]
    private void OpenPreamble()
    {
        if (!CanEdit)
            return;
        _selectedPreambleId = null;
        IsPreambleOpen = true;
    }

    [RelayCommand]
    private void ClosePreamble()
    {
        IsPreambleOpen = false;
        _selectedPreambleId = null;
        EndEdit();
    }

    [RelayCommand]
    private void SelectPreambleRow(CsvWorkspacePreambleRow? row)
    {
        if (row is not null && PreambleRows.Contains(row))
        {
            _selectedPreambleId = row.Id;
            InsertPreambleFieldCommand.NotifyCanExecuteChanged();
        }
    }

    private void RefreshPreambleRows(IReadOnlyList<CsvTemplateIssue> issues)
    {
        var problems = issues.Where(issue => issue.Target == "preamble").ToLookup(issue => issue.Id, StringComparer.Ordinal);
        var existing = PreambleRows.ToDictionary(row => row.Id, StringComparer.Ordinal);
        var rows = _definition.Preamble.Select(row =>
        {
            var item = existing.GetValueOrDefault(row.Id) ?? new(row.Id, EditPreambleRow);
            item.Update(row, problems[row.Id].FirstOrDefault()?.Message ?? "");
            return item;
        }).ToArray();
        Reconcile(PreambleRows, rows);
        if (!PreambleRows.Any(row => row.Id == _selectedPreambleId))
            _selectedPreambleId = null;
    }

    private void EditPreambleRow(string id, string property, string value)
    {
        var row = _definition.Preamble.FirstOrDefault(item => item.Id == id);
        if (row is null)
            return;
        Change(_ =>
        {
            if (property == nameof(CsvWorkspacePreambleRow.Label))
                row.Label = value;
            else
                row.Value = value;
        }, $"preamble:{id}:{property}");
    }

    private bool CanAddPreambleRow() => CanEdit && PreambleRows.Count < PreambleLimit;

    [RelayCommand(CanExecute = nameof(CanAddPreambleRow))]
    private void AddPreambleRow() => AddPreambleRow("", "");

    private void AddPreambleRow(string label, string value)
    {
        if (CanAddPreambleRow())
            Change(definition => definition.Preamble.Add(new() { Label = label, Value = value }));
    }

    [RelayCommand]
    private void RemovePreambleRow(CsvWorkspacePreambleRow? row)
    {
        if (row is not null)
            Change(definition => definition.Preamble.RemoveAll(item => item.Id == row.Id));
    }

    private bool CanInsertPreambleField() => CanEdit && SelectedPreambleField is not null
        && (_selectedPreambleId is not null || CanAddPreambleRow());

    [RelayCommand(CanExecute = nameof(CanInsertPreambleField))]
    private void InsertPreambleField()
    {
        if (SelectedPreambleField is not { } field)
            return;
        var row = PreambleRows.FirstOrDefault(item => item.Id == _selectedPreambleId);
        if (row is null)
            AddPreambleRow(field.Label, CsvTemplateDefinition.BindingExpression(field.Id));
        else
            InsertPreambleFieldAt(new(row, row.Value.Length, 0));
    }

    [RelayCommand]
    private void InsertPreambleFieldAt(CsvWorkspacePreambleInsertion? insertion)
    {
        if (!CanEdit || insertion is null || SelectedPreambleField is not { } field)
            return;
        var row = _definition.Preamble.FirstOrDefault(item => item.Id == insertion.Row.Id);
        if (row is null)
            return;
        var start = Math.Clamp(insertion.Start, 0, row.Value.Length);
        var length = Math.Clamp(insertion.Length, 0, row.Value.Length - start);
        var token = CsvTemplateDefinition.BindingExpression(field.Id);
        Change(_ => row.Value = row.Value.Remove(start, length).Insert(start, token));
    }
}
