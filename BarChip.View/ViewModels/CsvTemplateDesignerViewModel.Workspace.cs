using System.Collections.ObjectModel;
using BarChip.View.Models.Csv;
using BarChip.View.ViewModels.Csv;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel
{
    // 搜索、展开状态和窗口草稿只属于界面，不进入模板和撤销历史。
    public int WorkspaceTab { get; set => SetProperty(ref field, value); }
    public string PublicFilter { get; set { if (SetProperty(ref field, value)) RefreshWorkspaceFilters(); } } = "";
    public string MetricFilter { get; set { if (SetProperty(ref field, value)) RefreshWorkspaceFilters(); } } = "";
    public bool IsFormatExpanded { get; set => SetProperty(ref field, value); }
    public bool ResultMetricsExpanded { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(AllMetricsExpanded)); } } = true;
    public bool PointMetricsExpanded { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(AllMetricsExpanded)); } } = true;
    public bool AllMetricsExpanded => ResultMetricsExpanded && PointMetricsExpanded;
    public string ResultMetricCount => $"{ResultMetrics.Count(metric => metric.Selected)} / {ResultMetrics.Count}";
    public string PointMetricCount => $"{PointMetrics.Count(metric => metric.Selected)} / {PointMetrics.Count}";
    public ObservableCollection<CsvPublicFieldGroupViewModel> VisiblePublicGroups { get; } = [];
    public ObservableCollection<CsvEditorChoiceViewModel> VisibleResultMetrics { get; } = [];
    public ObservableCollection<CsvEditorChoiceViewModel> VisiblePointMetrics { get; } = [];
    public bool HasPublicMatches => VisiblePublicGroups.Count > 0;
    public bool HasMetricMatches => VisibleResultMetrics.Count + VisiblePointMetrics.Count > 0;
    public bool HasResultMetricMatches => VisibleResultMetrics.Count > 0;
    public bool HasPointMetricMatches => VisiblePointMetrics.Count > 0;
    public bool HasInfoRows => InfoRows.Any(row => !row.Blank);
    public bool HasColumnSelection => SelectedOutputColumn is not null;

    private string _selectedInfoId = "";
    private CsvPreviewInfoRow? _selectedInfoRow;
    public CsvPreviewInfoRow? SelectedInfoRow
    {
        get => _selectedInfoRow;
        set
        {
            if (_refreshing || !SetProperty(ref _selectedInfoRow, value)) return;
            _selectedInfoId = value?.FieldId ?? "";
        }
    }

    public string ColumnName { get; set { if (SetProperty(ref field, value)) ColumnNameError = ""; } } = "";
    public string ColumnNameError { get; private set => SetProperty(ref field, value); } = "";
    public int ColumnNameLimit => SelectedOutputColumn?.Group == "common" ? 80 : 150;

    [RelayCommand]
    private void ToggleFormat() => IsFormatExpanded = !IsFormatExpanded;

    [RelayCommand]
    private void ToggleMetricsExpansion()
    {
        var expand = !AllMetricsExpanded;
        ResultMetricsExpanded = PointMetricsExpanded = expand;
    }

    private void RefreshWorkspaceFilters()
    {
        static bool Matches(string query, params string[] values) => string.IsNullOrWhiteSpace(query)
            || values.Any(value => value.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase));
        Reconcile(VisiblePublicGroups, PublicGroups.Select(group => new CsvPublicFieldGroupViewModel(group.Label,
            group.Fields.Where(row => Matches(PublicFilter, row.Label, row.Id)).ToArray())).Where(group => group.Fields.Count > 0));
        Reconcile(VisibleResultMetrics, ResultMetrics.Where(metric => Matches(MetricFilter, metric.Label, metric.Key, metric.Unit)));
        Reconcile(VisiblePointMetrics, PointMetrics.Where(metric => Matches(MetricFilter, metric.Label, metric.Key, metric.Unit)));
        foreach (var name in new[] { nameof(HasPublicMatches), nameof(HasMetricMatches), nameof(HasResultMetricMatches),
            nameof(HasPointMetricMatches), nameof(ResultMetricCount), nameof(PointMetricCount) }) RaisePropertyChanged(name);
    }

    private void RefreshWorkspace()
    {
        RefreshWorkspaceFilters();
        SetProperty(ref _selectedInfoRow, InfoRows.FirstOrDefault(row => row.FieldId.Length > 0 && row.FieldId == _selectedInfoId), nameof(SelectedInfoRow));
        if (_selectedInfoRow is null) _selectedInfoId = "";
        RaisePropertyChanged(nameof(HasInfoRows));
    }

    [RelayCommand]
    private void CloseColumnEditor()
    {
        EndEdit();
        _selectedColumnKey = "";
        SelectedOutputColumn = null;
        foreach (var column in OutputColumns) column.IsSelected = false;
        RaisePropertyChanged(nameof(HasColumnSelection));
    }

    /// <summary>表头窗口先编辑草稿，点击应用才记录一次修改；取消不改变导出内容。</summary>
    [RelayCommand]
    private void EditColumn(CsvPreviewColumnViewModel column)
    {
        if (!CanEdit) return;
        EndEdit();
        _selectedColumnKey = column.Key;
        RefreshSelection();
        ColumnName = column.Header;
        ColumnNameError = "";
        RaisePropertyChanged(nameof(ColumnNameLimit));
        Overlay = "column";
    }

    [RelayCommand]
    private void ApplyColumnName()
    {
        if (!CanEdit || SelectedOutputColumn is not { } column) return;
        var name = ColumnName.Trim();
        if (name.Length == 0)
        {
            ColumnNameError = Language.LangService.Instance.GetValue("UiEnterAHeader");
            return;
        }
        if (name.Length > ColumnNameLimit) return;
        Change(definition =>
        {
            if (!definition.Overrides.TryGetValue(column.Key, out var edit)) definition.Overrides[column.Key] = edit = new();
            edit.Header = name;
            // 公共字段在文件开头和数据列共用名称，与左侧字段编辑保持一致。
            if (column.Group == "common")
            {
                var field = definition.PublicFields.FirstOrDefault(field => field.Id == column.Metric);
                if (field is null) definition.PublicFields.Add(new() { Id = column.Metric, Label = name });
                else field.Label = name;
            }
        });
        CloseOverlay();
    }

    [RelayCommand]
    private void RemoveHeader(CsvPreviewInfoRow row)
    {
        // 只取消文件开头输出；同字段在数据列中的选择保持不变。
        if (row.CanMove) Change(definition => definition.FileFields.Remove(row.FieldId));
    }
}
