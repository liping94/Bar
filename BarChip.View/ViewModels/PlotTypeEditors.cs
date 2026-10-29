using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BarChip.Flow;
using BarChip.View.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public abstract class PlotPropertyEditor : BarChip.Share.Localization.LocalizedBindableBase, IDataErrorInfo
{
    /// <summary>
    /// 错误信息。
    /// </summary>
    public abstract string Error { get; }
    public abstract string this[string name] { get; }
    /// <summary>
    /// 将数值转换为编辑器使用的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    protected static string N(double value) => value.ToString("G", CultureInfo.InvariantCulture);
    /// <summary>
    /// 将编辑器文本转换为数值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>解析后的坐标或样式数值。</returns>
    protected static double D(string value) => PlotConfigurationRules.Number(value, out var n) ? n : 0;
}

public sealed class PlotAxisEditor : PlotPropertyEditor
{
    /// <summary>
    /// 初始化 PlotAxisEditor 实例。
    /// </summary>
    /// <param name="axis">坐标轴。</param>
    public PlotAxisEditor(PlotAxisDefinition axis)
    {
        Id = axis.Id; Direction = axis.Direction; Title = axis.Title; TitleDisplay = axis.TitleDisplay; Position = axis.Position; Color = axis.Color;
        AutoRange = axis.AutoRange; Minimum = N(axis.Minimum); Maximum = N(axis.Maximum); AutomaticTicks = axis.AutomaticTicks;
        TickInterval = N(axis.TickInterval); TickFormat = axis.TickFormat; MinorDivisions = axis.MinorDivisions;
        ShowLabels = axis.ShowLabels; Visible = axis.Visible; Grid = axis.Grid;
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(Title) or nameof(Position)) { RaisePropertyChanged(nameof(DisplayName)); RaisePropertyChanged(nameof(PositionText)); } };
    }
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; }
    /// <summary>
    /// 取消令牌。
    /// </summary>
    public string Token => Id.ToUpperInvariant();
    /// <summary>
    /// 坐标轴方向。
    /// </summary>
    public PlotAxisDirection Direction { get; }
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 坐标轴标题的显示方式。
    /// </summary>
    public PlotAxisTitleDisplay TitleDisplay { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否为纵坐标轴。
    /// </summary>
    public bool IsYAxis => Direction == PlotAxisDirection.Y;
    /// <summary>
    /// 坐标轴位置。
    /// </summary>
    public PlotAxisPosition Position { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 颜色。
    /// </summary>
    public string Color { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否自动计算坐标轴范围。
    /// </summary>
    public bool AutoRange { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 范围下限。
    /// </summary>
    public string Minimum { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 范围上限。
    /// </summary>
    public string Maximum { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否自动计算刻度。
    /// </summary>
    public bool AutomaticTicks { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 主刻度间隔。
    /// </summary>
    public string TickInterval { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 刻度数字的格式字符串。
    /// </summary>
    public string TickFormat { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 主刻度之间的次刻度分段数。
    /// </summary>
    public int MinorDivisions { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示刻度标签。
    /// </summary>
    public bool ShowLabels { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否可见。
    /// </summary>
    public bool Visible { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否显示网格线。
    /// </summary>
    public bool Grid { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 显示名称。
    /// </summary>
    public string DisplayName => $"{Token} · {Title}";
    /// <summary>
    /// 坐标轴位置文本。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PositionText => Position switch { PlotAxisPosition.Left => BarChip.Language.LangService.Instance.GetValue("UiLeft"), PlotAxisPosition.Right => BarChip.Language.LangService.Instance.GetValue("UiRight"), PlotAxisPosition.Top => BarChip.Language.LangService.Instance.GetValue("UiTop"), _ => BarChip.Language.LangService.Instance.GetValue("UiBottom") };
    /// <summary>
    /// 可选位置。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public IEnumerable<PlotChoice<PlotAxisPosition>> Positions => (Direction == PlotAxisDirection.X
        ? new[] { PlotAxisPosition.Bottom, PlotAxisPosition.Top } : new[] { PlotAxisPosition.Left, PlotAxisPosition.Right })
        .Select(p => new PlotChoice<PlotAxisPosition>(p, p switch { PlotAxisPosition.Left => BarChip.Language.LangService.Instance.GetValue("UiLeft"), PlotAxisPosition.Right => BarChip.Language.LangService.Instance.GetValue("UiRight"), PlotAxisPosition.Top => BarChip.Language.LangService.Instance.GetValue("UiTop"), _ => BarChip.Language.LangService.Instance.GetValue("UiBottom") }));
    public override string this[string name] => name switch
    {
        nameof(Title) when Title?.Length > 60 => BarChip.Language.LangService.Instance.GetValue("UiTitleCannotExceed60Characters"),
        nameof(Color) when !PlotConfigurationRules.ValidColor(Color) => BarChip.Language.LangService.Instance.GetValue("UiColorMustUseRRGGBBFormat"),
        nameof(Minimum) when !PlotConfigurationRules.Number(Minimum, out _) => BarChip.Language.LangService.Instance.GetValue("CalInvalidNumber"),
        nameof(Maximum) when !PlotConfigurationRules.Number(Maximum, out _) => BarChip.Language.LangService.Instance.GetValue("CalInvalidNumber"),
        nameof(Minimum) or nameof(Maximum) when D(Minimum) >= D(Maximum) => BarChip.Language.LangService.Instance.GetValue("UiMinimumMustBeLessThanMaximum"),
        nameof(TickInterval) when !PlotConfigurationRules.Number(TickInterval, out var n) || n <= 0 => BarChip.Language.LangService.Instance.GetValue("UiTickIntervalMustBeGreaterThan0"),
        _ => ""
    };
    /// <summary>
    /// 错误信息。
    /// </summary>
    public override string Error => new[] { nameof(Title), nameof(Color), nameof(Minimum), nameof(Maximum), nameof(TickInterval) }.Select(n => this[n]).FirstOrDefault(s => s.Length > 0) ?? "";
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public PlotAxisDefinition Snapshot() => new() { Id = Id, Direction = Direction, Position = Position, Title = Title, TitleDisplay = TitleDisplay, Color = Color, AutoRange = AutoRange, Minimum = D(Minimum), Maximum = D(Maximum), AutomaticTicks = AutomaticTicks, TickInterval = D(TickInterval), TickFormat = TickFormat, MinorDivisions = MinorDivisions, ShowLabels = ShowLabels, Visible = Visible, Grid = Grid };
}

public sealed class PlotSeriesEditor : PlotPropertyEditor
{
    /// <summary>
    /// 初始化 PlotSeriesEditor 实例。
    /// </summary>
    /// <param name="s">当前处理的条目。</param>
    public PlotSeriesEditor(PlotSeriesDefinition s)
    { Id = s.Id; Name = s.Name; SourceKey = s.SourceKey; XAxisId = s.XAxisId; YAxisId = s.YAxisId; Color = s.Color; Width = N(s.Width); LineStyle = s.LineStyle; Marker = s.Marker; Opacity = s.Opacity * 100; Visible = s.Visible; }
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; }
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 曲线数值通道的数据键，用于匹配 Series 配置。
    /// </summary>
    public string SourceKey { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 曲线关联的横轴标识。
    /// </summary>
    public string XAxisId { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 曲线关联的纵轴标识。
    /// </summary>
    public string YAxisId { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 颜色。
    /// </summary>
    public string Color { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 曲线线宽的编辑文本。
    /// </summary>
    public string Width { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 曲线线型。
    /// </summary>
    public PlotLineStyle LineStyle { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 数据点标记形状。
    /// </summary>
    public PlotMarker Marker { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 不透明度，取值范围为 0 至 1。
    /// </summary>
    public double Opacity { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否可见。
    /// </summary>
    public bool Visible { get; set => SetProperty(ref field, value); }
    public override string this[string name] => name switch
    {
        nameof(Name) when string.IsNullOrWhiteSpace(Name) || Name.Length > 60 => BarChip.Language.LangService.Instance.GetValue("UiEnterANameWith160Characters"),
        nameof(SourceKey) when !PlotConfigurationRules.ValidId(SourceKey) => BarChip.Language.LangService.Instance.GetValue("UiDataKeysMustStartWithALetterAndContain"),
        nameof(Color) when !PlotConfigurationRules.ValidColor(Color) => BarChip.Language.LangService.Instance.GetValue("UiColorMustUseRRGGBBFormat"),
        nameof(Width) when !PlotConfigurationRules.Number(Width, out var n) || n < .5 || n > 8 => BarChip.Language.LangService.Instance.GetValue("UiLineWidthMustBeBetween05And8"),
        _ => ""
    };
    /// <summary>
    /// 错误信息。
    /// </summary>
    public override string Error => new[] { nameof(Name), nameof(SourceKey), nameof(Color), nameof(Width) }.Select(n => this[n]).FirstOrDefault(s => s.Length > 0) ?? "";
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public PlotSeriesDefinition Snapshot() => new() { Id = Id, Name = Name, SourceKey = SourceKey, XAxisId = XAxisId, YAxisId = YAxisId, Color = Color, Width = D(Width), LineStyle = LineStyle, Marker = Marker, Opacity = Opacity / 100, Visible = Visible };
}

public sealed class PlotTypeEditor : BarChip.Share.Localization.LocalizedBindableBase
{
    private bool _restoring;
    /// <summary>
    /// 初始化 PlotTypeEditor 实例。
    /// </summary>
    /// <param name="definition">配置定义。</param>
    /// <param name="isNew">是否为新建条目。</param>
    public PlotTypeEditor(PlotTypeDefinition definition, bool isNew = false)
    {
        Saved = isNew ? null : definition.Snapshot(); ConfigId = definition.ConfigId; Restore(definition); IsDirty = isNew;
        Axes.CollectionChanged += (_, e) => { if (e.OldItems is not null) foreach (PlotAxisEditor a in e.OldItems) a.PropertyChanged -= ChildChanged; if (e.NewItems is not null) foreach (PlotAxisEditor a in e.NewItems) a.PropertyChanged += ChildChanged; Edited(); };
        Series.CollectionChanged += (_, e) => { if (e.OldItems is not null) foreach (PlotSeriesEditor s in e.OldItems) s.PropertyChanged -= ChildChanged; if (e.NewItems is not null) foreach (PlotSeriesEditor s in e.NewItems) s.PropertyChanged += ChildChanged; Edited(); };
        ActionIds.CollectionChanged += (_, _) => Edited();
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(Name) or nameof(Title) or nameof(Subtitle) or nameof(ShowTitle) or nameof(ShowLegend) or nameof(LegendPosition) or nameof(ShowGrid) or nameof(ShowMinorGrid) or nameof(ComparisonEnabled)) Edited(); };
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
    [BarChip.Language.LocalizedProperty] public string Status => Saved is null ? BarChip.Language.LangService.Instance.GetValue("UiNewDraft") : IsDirty ? BarChip.Language.LangService.Instance.GetValue("UiUnsavedChanges2") : BarChip.Language.LangService.Instance.Format("UiSavedV0", Saved.Revision);
    /// <summary>
    /// 坐标轴配置集合。
    /// </summary>
    public ObservableCollection<PlotAxisEditor> Axes { get; } = new();
    /// <summary>
    /// 曲线系列配置集合。
    /// </summary>
    public ObservableCollection<PlotSeriesEditor> Series { get; } = new();
    /// <summary>
    /// 与此曲线类型关联的 Action 目录键集合。
    /// </summary>
    public ObservableCollection<string> ActionIds { get; } = new();
    /// <summary>
    /// 横坐标轴集合。
    /// </summary>
    public IEnumerable<PlotAxisEditor> XAxes => Axes.Where(a => a.Direction == PlotAxisDirection.X);
    /// <summary>
    /// 纵坐标轴集合。
    /// </summary>
    public IEnumerable<PlotAxisEditor> YAxes => Axes.Where(a => a.Direction == PlotAxisDirection.Y);
    /// <summary>
    /// 摘要信息。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Summary => BarChip.Language.LangService.Instance.Format("Ui0XAxes1YAxes2Series", XAxes.Count(), YAxes.Count(), Series.Count);
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error => Axes.Select(a => a.Error).Concat(Series.Select(s => s.Error)).FirstOrDefault(e => e.Length > 0) ?? PlotConfigurationRules.Validate(Snapshot()) ?? "";
    /// <summary>
    /// 在子级对象变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ChildChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 语言只刷新显示和选项列表，不能让已保存的曲线变成待保存草稿。
        if (e.PropertyName is not (nameof(PlotAxisEditor.DisplayName) or nameof(PlotAxisEditor.PositionText) or nameof(PlotAxisEditor.Positions))) Edited();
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
    public PlotTypeDefinition Snapshot() => new() { ConfigId = ConfigId, Name = Name, Revision = Saved?.Revision ?? 0, Title = Title, Subtitle = Subtitle, ShowTitle = ShowTitle, ShowLegend = ShowLegend, LegendPosition = LegendPosition, ShowGrid = ShowGrid, ShowMinorGrid = ShowMinorGrid, Axes = Axes.Select(a => a.Snapshot()).ToArray(), Series = Series.Select(s => s.Snapshot()).ToArray(), ActionIds = ActionIds.ToArray(), ComparisonEnabled = ComparisonEnabled };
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
        Axes.Clear(); Series.Clear(); ActionIds.Clear(); Name = definition.Name; Title = definition.Title; Subtitle = definition.Subtitle; ShowTitle = definition.ShowTitle; ShowLegend = definition.ShowLegend; LegendPosition = definition.LegendPosition; ShowGrid = definition.ShowGrid; ShowMinorGrid = definition.ShowMinorGrid;
        foreach (var a in definition.Axes) { var item = new PlotAxisEditor(a); Axes.Add(item); item.PropertyChanged -= ChildChanged; item.PropertyChanged += ChildChanged; }
        foreach (var s in definition.Series) { var item = new PlotSeriesEditor(s); Series.Add(item); item.PropertyChanged -= ChildChanged; item.PropertyChanged += ChildChanged; }
        foreach (var id in definition.ActionIds ?? []) ActionIds.Add(id);
        ComparisonEnabled = definition.ComparisonEnabled;
        _restoring = false; IsDirty = false; foreach (var p in new[] { nameof(Status), nameof(Error), nameof(XAxes), nameof(YAxes), nameof(Summary) }) RaisePropertyChanged(p);
    }
    /// <summary>
    /// 根据当前 Series 配置构造示例曲线。
    /// </summary>
    /// <returns>按数据键标识的曲线系列集合。</returns>
    public IReadOnlyList<OperationCurveSeries> PreviewData()
    {
        var result = new Dictionary<string, OperationCurveSeries>(StringComparer.Ordinal);
        foreach (var series in Series)
        {
            if (result.ContainsKey(series.SourceKey)) continue;
            var x = Axes.FirstOrDefault(axis => axis.Id == series.XAxisId)?.Snapshot(); var y = Axes.FirstOrDefault(axis => axis.Id == series.YAxisId)?.Snapshot(); if (x is null || y is null) continue;
            var xs = Enumerable.Range(0, 81).Select(i => x.Minimum + (x.Maximum - x.Minimum) * i / 80).ToArray();
            var span = y.Maximum - y.Minimum;
            var ys = Enumerable.Range(0, 81).Select(i =>
            {
                var t = i / 80d;
                var normalized = .5 + .35 * Math.Sin((t * 2.5 + result.Count * .23) * Math.PI);
                return y.Minimum + span * normalized;
            }).ToArray();
            result[series.SourceKey] = new(series.Name, xs, ys) { SourceKey = series.SourceKey };
        }
        return result.Values.ToArray();
    }
}

/// <summary>
/// 曲线编辑器的通用选项。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Name">名称。</param>
public sealed record PlotChoice<T>(T Value, string Name);

/// <summary>
/// 初始化 PlotActionChoice 实例。
/// </summary>
/// <param name="id">稳定标识。</param>
/// <param name="name">名称。</param>
/// <param name="available">是否可用。</param>
/// <param name="associated">是否已关联。</param>
/// <param name="ownerName">所属对象名称。</param>
/// <param name="changed">状态变化后的回调。</param>
public sealed class PlotActionChoice(string id, string name, bool available, bool associated,
    string ownerName, Action<PlotActionChoice, bool> changed) : BarChip.Share.Localization.LocalizedBindableBase
{
    private bool _setting;
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; } = id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; } = name;
    /// <summary>
    /// 是否可用。
    /// </summary>
    public bool IsAvailable { get; } = available;
    /// <summary>
    /// 所属对象名称。
    /// </summary>
    public string OwnerName { get; } = ownerName;
    /// <summary>
    /// 是否已建立来源关联。
    /// </summary>
    public bool IsAssociated
    {
        get;
        set
        {
            if (!SetProperty(ref field, value) || _setting) return;
            changed(this, value);
            RaisePropertyChanged(nameof(IsEnabled));
            RaisePropertyChanged(nameof(Status));
        }
    } = associated;
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled => OwnerName.Length == 0 || IsAssociated;
    /// <summary>
    /// 状态说明。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Status => OwnerName.Length > 0 ? BarChip.Language.LangService.Instance.Format("UiLinked0", OwnerName) : !IsAvailable ? BarChip.Language.LangService.Instance.GetValue("UiAssemblyNotLoaded") : IsAssociated ? BarChip.Language.LangService.Instance.GetValue("UiLinked") : BarChip.Language.LangService.Instance.GetValue("UiAvailableToLink");

    /// <summary>
    /// 设置 Action 来源的关联和占用状态。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    public void SetAssociation(bool value)
    {
        _setting = true;
        IsAssociated = value;
        _setting = false;
        RaisePropertyChanged(nameof(IsEnabled));
        RaisePropertyChanged(nameof(Status));
    }
}
