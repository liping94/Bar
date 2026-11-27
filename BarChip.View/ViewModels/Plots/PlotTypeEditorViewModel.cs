using BarChip.Flow.Operation;
using System.Collections.ObjectModel;
using System.ComponentModel;
using BarChip.View.Models;

namespace BarChip.View.ViewModels.Plots;

public sealed class PlotTypeEditorViewModel : PlotPropertyEditorViewModel
{
    private static readonly PlotOverlapPointStyle DefaultOverlapPointStyle = new();
    private bool _restoring;
    private readonly Dictionary<Guid, PlotOverlapPointStyle> _overlapPointStyles = new();
    /// <summary>
    /// 初始化 PlotTypeEditorViewModel 实例。
    /// </summary>
    /// <param name="definition">配置定义。</param>
    /// <param name="isNew">是否为新建条目。</param>
    public PlotTypeEditorViewModel(PlotTypeDefinition definition, bool isNew = false)
    {
        Saved = isNew ? null : definition.Snapshot(); ConfigId = definition.ConfigId; Restore(definition); IsDirty = isNew;
        Axes.CollectionChanged += (_, e) => { if (e.OldItems is not null) foreach (PlotAxisEditorViewModel a in e.OldItems) a.PropertyChanged -= ChildChanged; if (e.NewItems is not null) foreach (PlotAxisEditorViewModel a in e.NewItems) a.PropertyChanged += ChildChanged; Edited(); };
        Series.CollectionChanged += (_, e) => { if (e.OldItems is not null) foreach (PlotSeriesEditorViewModel s in e.OldItems) s.PropertyChanged -= ChildChanged; if (e.NewItems is not null) foreach (PlotSeriesEditorViewModel s in e.NewItems) s.PropertyChanged += ChildChanged; Edited(); };
        ActionIds.CollectionChanged += (_, _) => Edited();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Name) or nameof(Title) or nameof(Subtitle) or nameof(ShowTitle)
                or nameof(ShowLegend) or nameof(LegendPosition) or nameof(ShowOverlapLegend) or nameof(OverlapLegendPosition)
                or nameof(YAxisSpacing) or nameof(ShowGrid) or nameof(ShowMinorGrid) or nameof(ComparisonEnabled))
                Edited();
        };
    }
    public event EventHandler? EditedEvent;
    /// <summary>
    /// 已保存的状态。
    /// </summary>
    public PlotTypeDefinition? Saved { get; private set; }
    /// <summary>
    /// 曲线类型的稳定配置标识。
    /// </summary>
    public string ConfigId { get; }
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 副标题。
    /// </summary>
    public string Subtitle { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否显示标题。
    /// </summary>
    public bool ShowTitle { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示图例。
    /// </summary>
    public bool ShowLegend { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 图例位置。
    /// </summary>
    public PlotLegendPosition LegendPosition { get; set => SetProperty(ref field, value); }
    /// <summary>是否显示叠加图的点位图例。</summary>
    public bool ShowOverlapLegend { get; set => SetProperty(ref field, value); }
    /// <summary>叠加图的点位图例位置。</summary>
    public PlotLegendPosition OverlapLegendPosition { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 同侧 Y 轴的最小水平间距文本；0 表示自动布局。
    /// </summary>
    public string YAxisSpacing { get; set => SetProperty(ref field, value); } = "0";
    /// <summary>
    /// 是否显示主网格线。
    /// </summary>
    public bool ShowGrid { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示次网格线。
    /// </summary>
    public bool ShowMinorGrid { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否允许参与曲线对比。
    /// </summary>
    public bool ComparisonEnabled { get; set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 是否存在未保存的修改。
    /// </summary>
    public bool IsDirty { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 状态说明。
    /// </summary>
    [Language.LocalizedProperty] public string Status => Saved is null ? Language.LangService.Instance.GetValue("UiNewDraft") : IsDirty ? Language.LangService.Instance.GetValue("UiUnsavedChanges2") : Language.LangService.Instance.Format("UiSavedV0", Saved.Revision);
    /// <summary>
    /// 坐标轴配置集合。
    /// </summary>
    public ObservableCollection<PlotAxisEditorViewModel> Axes { get; } = new();
    /// <summary>
    /// 曲线系列配置集合。
    /// </summary>
    public ObservableCollection<PlotSeriesEditorViewModel> Series { get; } = new();
    /// <summary>
    /// 与此曲线类型关联的 Action 目录键集合。
    /// </summary>
    public ObservableCollection<string> ActionIds { get; } = new();
    internal bool HasOverlapPointStyles => _overlapPointStyles.Count > 0;

    internal PlotOverlapPointStyle GetOverlapPointStyle(Guid pointId) =>
        _overlapPointStyles.GetValueOrDefault(pointId, DefaultOverlapPointStyle);

    /// <summary>只保存点位的自定义样式，修改随曲线类型草稿保存或撤销。</summary>
    internal void SetOverlapPointStyle(Guid pointId, PlotOverlapPointStyle style)
    {
        if (pointId == Guid.Empty || !PlotConfigurationRules.ValidOverlapPointStyle(style)) return;
        style = style with { Color = style.Color?.ToUpperInvariant() };
        if (GetOverlapPointStyle(pointId) == style) return;
        if (style == DefaultOverlapPointStyle)
        {
            _overlapPointStyles.Remove(pointId);
        }
        else
        {
            _overlapPointStyles[pointId] = style;
        }
        Edited();
    }

    internal void ResetOverlapPointStyles()
    {
        if (!HasOverlapPointStyles) return;
        _overlapPointStyles.Clear();
        Edited();
    }
    /// <summary>
    /// 横坐标轴集合。
    /// </summary>
    public IEnumerable<PlotAxisEditorViewModel> XAxes => Axes.Where(a => a.Direction == PlotAxisDirection.X);
    /// <summary>
    /// 纵坐标轴集合。
    /// </summary>
    public IEnumerable<PlotAxisEditorViewModel> YAxes => Axes.Where(a => a.Direction == PlotAxisDirection.Y);
    /// <summary>
    /// 摘要信息。
    /// </summary>
    [Language.LocalizedProperty] public string Summary => Language.LangService.Instance.Format("Ui0XAxes1YAxes2Series", XAxes.Count(), YAxes.Count(), Series.Count);
    /// <summary>
    /// 错误信息。
    /// </summary>
    public override string Error => Axes.Select(a => a.Error).Concat(Series.Select(s => s.Error)).Prepend(this[nameof(YAxisSpacing)]).FirstOrDefault(e => e.Length > 0) ?? PlotConfigurationRules.Validate(Snapshot()) ?? "";
    /// <summary>
    /// 在输入框旁显示图表属性的校验结果。
    /// </summary>
    public override string this[string name] => name switch
    {
        nameof(YAxisSpacing) when !PlotConfigurationRules.Number(YAxisSpacing, out var spacing) || spacing is < 0 or > 200 => Language.LangService.Instance.GetValue("UiYAxisSpacingMustBeBetween0And200"),
        _ => ""
    };
    /// <summary>
    /// 在子级对象变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ChildChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 语言只刷新显示和选项列表，不能让已保存的曲线变成待保存草稿。
        if (e.PropertyName is not (nameof(PlotAxisEditorViewModel.DisplayName) or nameof(PlotAxisEditorViewModel.PositionText) or nameof(PlotAxisEditorViewModel.Positions))) Edited();
    }
    /// <summary>
    /// 标记编辑内容变化并刷新相关状态。
    /// </summary>
    private void Edited()
    {
        if (_restoring) return; IsDirty = true;
        foreach (var p in new[] { nameof(Status), nameof(Error), nameof(XAxes), nameof(YAxes), nameof(Summary) }) RaisePropertyChanged(p);
        EditedEvent?.Invoke(this, EventArgs.Empty);
    }
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public PlotTypeDefinition Snapshot() => new()
    {
        ConfigId = ConfigId, Name = Name, Revision = Saved?.Revision ?? 0, Title = Title, Subtitle = Subtitle,
        ShowTitle = ShowTitle, ShowLegend = ShowLegend, LegendPosition = LegendPosition, YAxisSpacing = D(YAxisSpacing),
        ShowOverlapLegend = ShowOverlapLegend, OverlapLegendPosition = OverlapLegendPosition,
        ShowGrid = ShowGrid, ShowMinorGrid = ShowMinorGrid, Axes = Axes.Select(a => a.Snapshot()).ToArray(),
        Series = Series.Select(s => s.Snapshot()).ToArray(), ActionIds = ActionIds.ToArray(),
        ComparisonEnabled = ComparisonEnabled, OverlapPointStyles = new(_overlapPointStyles)
    };
    /// <summary>
    /// 接受已保存的状态。
    /// </summary>
    /// <param name="saved">已保存的状态。</param>
    public void AcceptSaved(PlotTypeDefinition saved) { Saved = saved.Snapshot(); IsDirty = false; RaisePropertyChanged(nameof(Status)); }
    /// <summary>
    /// 恢复已保存的曲线配置。
    /// </summary>
    /// <param name="definition">配置定义。</param>
    public void Restore(PlotTypeDefinition definition)
    {
        _restoring = true;
        foreach (var a in Axes) a.PropertyChanged -= ChildChanged; foreach (var s in Series) s.PropertyChanged -= ChildChanged;
        Axes.Clear(); Series.Clear(); ActionIds.Clear(); Name = definition.Name; Title = definition.Title; Subtitle = definition.Subtitle; ShowTitle = definition.ShowTitle; ShowLegend = definition.ShowLegend; LegendPosition = definition.LegendPosition; YAxisSpacing = N(definition.YAxisSpacing); ShowGrid = definition.ShowGrid; ShowMinorGrid = definition.ShowMinorGrid;
        ShowOverlapLegend = definition.ShowOverlapLegend;
        OverlapLegendPosition = definition.OverlapLegendPosition;
        foreach (var a in definition.Axes) { var item = new PlotAxisEditorViewModel(a); Axes.Add(item); item.PropertyChanged -= ChildChanged; item.PropertyChanged += ChildChanged; }
        foreach (var s in definition.Series) { var item = new PlotSeriesEditorViewModel(s); Series.Add(item); item.PropertyChanged -= ChildChanged; item.PropertyChanged += ChildChanged; }
        foreach (var id in definition.ActionIds ?? []) ActionIds.Add(id);
        _overlapPointStyles.Clear();
        foreach (var entry in definition.OverlapPointStyles)
        {
            var style = entry.Value with { Color = entry.Value.Color?.ToUpperInvariant() };
            if (style != DefaultOverlapPointStyle) _overlapPointStyles.Add(entry.Key, style);
        }
        ComparisonEnabled = definition.ComparisonEnabled;
        _restoring = false; IsDirty = false; foreach (var p in new[] { nameof(Status), nameof(Error), nameof(XAxes), nameof(YAxes), nameof(Summary) }) RaisePropertyChanged(p);
    }
    /// <summary>
    /// 根据当前 Series 配置构造示例曲线。
    /// </summary>
    /// <returns>按数据键标识的曲线系列集合。</returns>
    internal static IReadOnlyList<OperationCurveSeries> PreviewData(PlotTypeDefinition definition, int pointPosition = 0)
    {
        var result = new Dictionary<string, OperationCurveSeries>(StringComparer.Ordinal);
        foreach (var series in definition.Series)
        {
            if (result.ContainsKey(series.SourceKey)) continue;
            var x = definition.Axes.FirstOrDefault(axis => axis.Id == series.XAxisId);
            var y = definition.Axes.FirstOrDefault(axis => axis.Id == series.YAxisId);
            if (x is null || y is null) continue;
            var xs = Enumerable.Range(0, 81).Select(i => x.Minimum + (x.Maximum - x.Minimum) * i / 80).ToArray();
            var span = y.Maximum - y.Minimum;
            var ys = Enumerable.Range(0, 81).Select(i =>
            {
                var t = i / 80d;
                // 同一通道的各点使用不同相位，预览时能直接辨认每条线。
                var normalized = .5 + .35 * Math.Sin((t * 2.5 + result.Count * .23 + pointPosition * .17) * Math.PI);
                return y.Minimum + span * normalized;
            }).ToArray();
            result[series.SourceKey] = new(series.Name, xs, ys) { SourceKey = series.SourceKey };
        }
        return result.Values.ToArray();
    }
}
