using BarChip.Common.Models;
using BarChip.View.Models;
using BarChip.View.Services.Evaluation;
using BarChip.View.Services.Operation;
using BarChip.View.ViewModels.Plots;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class CurvilinearViewModel
{
    private PointSourceObserver? _overlapPointObserver;
    private (PlotTypeEditorViewModel Type, Guid PointId)? _overlapColorTarget;
    private PlotTypeEditorViewModel? _overlapPointsType;

    private const int OverlapInspectorTab = 4;
    public bool SupportsOverlap { get; private set => SetProperty(ref field, value); }
    public IReadOnlyList<PlotOverlapPointEditorViewModel> OverlapPoints { get; private set => SetProperty(ref field, value); } = [];
    public PlotOverlapPointEditorViewModel? SelectedOverlapPoint
    {
        get;
        set
        {
            if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(HasSelectedOverlapPoint));
        }
    }

    public bool HasOverlapPoints => OverlapPoints.Count > 0;
    public bool HasSelectedOverlapPoint => SelectedOverlapPoint is not null;
    public bool HasOverlapPointStyles => SelectedType?.HasOverlapPointStyles == true;

    public bool ShowOverlapPreview
    {
        get;
        set
        {
            if (!SetProperty(ref field, value && SupportsOverlap && HasOverlapPoints)) return;
            RaisePropertyChanged(nameof(ShowSinglePointPreview));
            UpdateOverlapPreview();
        }
    }

    public bool ShowSinglePointPreview
    {
        get => !ShowOverlapPreview;
        set { if (value) ShowOverlapPreview = false; }
    }

    public IReadOnlyList<OperationOverlapTrace>? PreviewOverlapTraces { get; private set => SetProperty(ref field, value); }

    private void UpdateOverlapSettings()
    {
        var type = SelectedType;
        SupportsOverlap = type?.ActionIds.Any(id =>
            _actionCatalog.Find(id)?.Metadata.PointSource == OperationChartInstances.SpectrumPointSource) == true;

        // 与运行点计划一样按 Index 稳定排序，使用 PointId 关联样式。
        var points = SupportsOverlap ? Station?.SpectralCondition?.ConditionItems.OrderBy(point => point.Index).ToArray() ?? [] : [];
        var names = points.Select((point, position) => string.IsNullOrWhiteSpace(point.Name)
            ? Language.LangService.Instance.Format("UiPoint0", position + 1) : point.Name).ToArray();
        var duplicateNames = names.GroupBy(name => name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var choices = points.Select((point, position) => (Id: point.PointId, Position: position,
            Name: duplicateNames.Contains(names[position]) ? $"#{position + 1} · {names[position]}" : names[position])).ToArray();

        // 样式更新时保留行对象和选择，避免滚动位置或输入焦点被重置。
        var sameType = ReferenceEquals(_overlapPointsType, type);
        if (!sameType || !OverlapPoints.Select(point => (point.Id, point.Position, point.Name)).SequenceEqual(choices))
        {
            var selectedId = sameType ? SelectedOverlapPoint?.Id : null;
            _overlapPointsType = type;
            OverlapPoints = choices.Select(point => new PlotOverlapPointEditorViewModel(
                point.Id, point.Position, point.Name, SetOverlapPointStyle)).ToArray();
            SelectedOverlapPoint = OverlapPoints.FirstOrDefault(point => point.Id == selectedId) ?? OverlapPoints.FirstOrDefault();
            RaisePropertyChanged(nameof(HasOverlapPoints));
        }
        var series = type?.Series.FirstOrDefault(item => item.Visible);
        var defaultWidth = PlotConfigurationRules.Number(series?.Width, out var width) && width is >= .5 and <= 8
            ? width : new PlotSeriesDefinition().Width;
        foreach (var point in OverlapPoints)
            point.Refresh(type!.GetOverlapPointStyle(point.Id), defaultWidth);

        RaisePropertyChanged(nameof(HasOverlapPointStyles));
        if (!SupportsOverlap || !HasOverlapPoints) ShowOverlapPreview = false;
        if (!SupportsOverlap && InspectorTab == OverlapInspectorTab) InspectorTab = 2;
    }

    private void UpdateOverlapPreview()
    {
        PreviewOverlapTraces = ShowOverlapPreview && PreviewConfiguration is { } configuration
            && configuration.ConfigId == SelectedType?.ConfigId
            ? OverlapPoints.SelectMany(point => PlotTypeEditorViewModel.PreviewData(configuration, point.Position)
                .Select(series => new OperationOverlapTrace(point.Position, point.Name, series, point.Id))).ToArray()
            : null;
    }

    [RelayCommand]
    private void OpenOverlapPointColor(PlotOverlapPointEditorViewModel? point)
    {
        if (!CanEdit || !SupportsOverlap || SelectedType is not { } type || point is null
            || !OverlapPoints.Contains(point)) return;
        SelectedOverlapPoint = point;
        _overlapColorTarget = (type, point.Id);
        ColorDraft = point.Color;
        IsColorOpen = true;
    }

    private void ConfirmOverlapPointColor(PlotTypeEditorViewModel type, Guid pointId)
    {
        // 选择器打开期间可能切换工位、图表或删除点，确认时检查原目标仍属于当前编辑范围。
        if (!CanEdit || !SupportsOverlap || !ReferenceEquals(type, SelectedType)
            || !OverlapPoints.Any(point => point.Id == pointId)) return;
        type.SetOverlapPointStyle(pointId, type.GetOverlapPointStyle(pointId) with { Color = ColorDraft });
        ShowOverlapPreview = true;
    }

    [RelayCommand]
    private void ResetOverlapPointColor(PlotOverlapPointEditorViewModel? point)
    {
        if (point is not null && SelectedType is { } type)
            SetOverlapPointStyle(point, type.GetOverlapPointStyle(point.Id) with { Color = null });
    }

    [RelayCommand]
    private void ResetOverlapPointStyle(PlotOverlapPointEditorViewModel? point)
    {
        if (point is not null) SetOverlapPointStyle(point, new PlotOverlapPointStyle());
    }

    private void SetOverlapPointStyle(PlotOverlapPointEditorViewModel point, PlotOverlapPointStyle style)
    {
        if (!CanEdit || !SupportsOverlap || !OverlapPoints.Contains(point)) return;
        SelectedType!.SetOverlapPointStyle(point.Id, style);
        ShowOverlapPreview = true;
    }

    [RelayCommand]
    private void ResetOverlapStyles()
    {
        if (!CanEdit || !SupportsOverlap) return;
        SelectedType!.ResetOverlapPointStyles();
        if (HasOverlapPoints) ShowOverlapPreview = true;
    }
}
