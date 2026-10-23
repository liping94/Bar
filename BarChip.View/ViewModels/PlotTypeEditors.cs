using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using BarChip.Flow;
using BarChip.View.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public abstract class PlotPropertyEditor : BindableBase, IDataErrorInfo
{
    public abstract string Error { get; }
    public abstract string this[string name] { get; }
    protected static string N(double value) => value.ToString("G", CultureInfo.InvariantCulture);
    protected static double D(string value) => PlotConfigurationRules.Number(value, out var n) ? n : 0;
}

public sealed class PlotAxisEditor : PlotPropertyEditor
{
    public PlotAxisEditor(PlotAxisDefinition axis)
    {
        Id = axis.Id; Direction = axis.Direction; Title = axis.Title; Position = axis.Position; Color = axis.Color;
        AutoRange = axis.AutoRange; Minimum = N(axis.Minimum); Maximum = N(axis.Maximum); AutomaticTicks = axis.AutomaticTicks;
        TickInterval = N(axis.TickInterval); TickFormat = axis.TickFormat; MinorDivisions = axis.MinorDivisions;
        ShowLabels = axis.ShowLabels; Visible = axis.Visible; Grid = axis.Grid;
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(Title) or nameof(Position)) { RaisePropertyChanged(nameof(DisplayName)); RaisePropertyChanged(nameof(PositionText)); } };
    }
    public string Id { get; }
    public string Token => Id.ToUpperInvariant();
    public PlotAxisDirection Direction { get; }
    public string Title { get; set => SetProperty(ref field, value); }
    public PlotAxisPosition Position { get; set => SetProperty(ref field, value); }
    public string Color { get; set => SetProperty(ref field, value); }
    public bool AutoRange { get; set => SetProperty(ref field, value); }
    public string Minimum { get; set => SetProperty(ref field, value); }
    public string Maximum { get; set => SetProperty(ref field, value); }
    public bool AutomaticTicks { get; set => SetProperty(ref field, value); }
    public string TickInterval { get; set => SetProperty(ref field, value); }
    public string TickFormat { get; set => SetProperty(ref field, value); }
    public int MinorDivisions { get; set => SetProperty(ref field, value); }
    public bool ShowLabels { get; set => SetProperty(ref field, value); }
    public bool Visible { get; set => SetProperty(ref field, value); }
    public bool Grid { get; set => SetProperty(ref field, value); }
    public string DisplayName => $"{Token} · {Title}";
    public string PositionText => Position switch { PlotAxisPosition.Left => "左侧", PlotAxisPosition.Right => "右侧", PlotAxisPosition.Top => "顶部", _ => "底部" };
    public IEnumerable<PlotChoice<PlotAxisPosition>> Positions => (Direction == PlotAxisDirection.X
        ? new[] { PlotAxisPosition.Bottom, PlotAxisPosition.Top } : new[] { PlotAxisPosition.Left, PlotAxisPosition.Right })
        .Select(p => new PlotChoice<PlotAxisPosition>(p, p switch { PlotAxisPosition.Left => "左侧", PlotAxisPosition.Right => "右侧", PlotAxisPosition.Top => "顶部", _ => "底部" }));
    public override string this[string name] => name switch
    {
        nameof(Title) when Title?.Length > 60 => "标题不能超过 60 字。",
        nameof(Color) when !PlotConfigurationRules.ValidColor(Color) => "颜色格式为 #RRGGBB。",
        nameof(Minimum) when !PlotConfigurationRules.Number(Minimum, out _) => "请输入有效数值。",
        nameof(Maximum) when !PlotConfigurationRules.Number(Maximum, out _) => "请输入有效数值。",
        nameof(Minimum) or nameof(Maximum) when D(Minimum) >= D(Maximum) => "最小值必须小于最大值。",
        nameof(TickInterval) when !PlotConfigurationRules.Number(TickInterval, out var n) || n <= 0 => "刻度间隔必须大于 0。",
        _ => ""
    };
    public override string Error => new[] { nameof(Title), nameof(Color), nameof(Minimum), nameof(Maximum), nameof(TickInterval) }.Select(n => this[n]).FirstOrDefault(s => s.Length > 0) ?? "";
    public PlotAxisDefinition Snapshot() => new() { Id = Id, Direction = Direction, Position = Position, Title = Title, Color = Color, AutoRange = AutoRange, Minimum = D(Minimum), Maximum = D(Maximum), AutomaticTicks = AutomaticTicks, TickInterval = D(TickInterval), TickFormat = TickFormat, MinorDivisions = MinorDivisions, ShowLabels = ShowLabels, Visible = Visible, Grid = Grid };
}

public sealed class PlotSeriesEditor : PlotPropertyEditor
{
    public PlotSeriesEditor(PlotSeriesDefinition s)
    { Id = s.Id; Name = s.Name; SourceKey = s.SourceKey; XAxisId = s.XAxisId; YAxisId = s.YAxisId; Color = s.Color; Width = N(s.Width); LineStyle = s.LineStyle; Marker = s.Marker; Opacity = s.Opacity * 100; Visible = s.Visible; }
    public string Id { get; }
    public string Name { get; set => SetProperty(ref field, value); }
    public string SourceKey { get; set => SetProperty(ref field, value); }
    public string XAxisId { get; set => SetProperty(ref field, value); }
    public string YAxisId { get; set => SetProperty(ref field, value); }
    public string Color { get; set => SetProperty(ref field, value); }
    public string Width { get; set => SetProperty(ref field, value); }
    public PlotLineStyle LineStyle { get; set => SetProperty(ref field, value); }
    public PlotMarker Marker { get; set => SetProperty(ref field, value); }
    public double Opacity { get; set => SetProperty(ref field, value); }
    public bool Visible { get; set => SetProperty(ref field, value); }
    public override string this[string name] => name switch
    {
        nameof(Name) when string.IsNullOrWhiteSpace(Name) || Name.Length > 60 => "请输入 1–60 字的名称。",
        nameof(SourceKey) when !PlotConfigurationRules.ValidId(SourceKey) => "数据键以字母开头，可使用字母、数字、点、下划线和连字符。",
        nameof(Color) when !PlotConfigurationRules.ValidColor(Color) => "颜色格式为 #RRGGBB。",
        nameof(Width) when !PlotConfigurationRules.Number(Width, out var n) || n < .5 || n > 8 => "线宽范围为 0.5–8。",
        _ => ""
    };
    public override string Error => new[] { nameof(Name), nameof(SourceKey), nameof(Color), nameof(Width) }.Select(n => this[n]).FirstOrDefault(s => s.Length > 0) ?? "";
    public PlotSeriesDefinition Snapshot() => new() { Id = Id, Name = Name, SourceKey = SourceKey, XAxisId = XAxisId, YAxisId = YAxisId, Color = Color, Width = D(Width), LineStyle = LineStyle, Marker = Marker, Opacity = Opacity / 100, Visible = Visible };
}

public sealed class PlotTypeEditor : BindableBase
{
    private bool _restoring;
    private readonly Dictionary<string, OperationCurveSeries> _previewSources = new();
    public PlotTypeEditor(PlotTypeDefinition definition, bool isNew = false)
    {
        Saved = isNew ? null : definition.Snapshot(); ConfigId = definition.ConfigId; Restore(definition); IsDirty = isNew;
        Axes.CollectionChanged += (_, e) => { if (e.OldItems is not null) foreach (PlotAxisEditor a in e.OldItems) a.PropertyChanged -= ChildChanged; if (e.NewItems is not null) foreach (PlotAxisEditor a in e.NewItems) a.PropertyChanged += ChildChanged; Edited(); };
        Series.CollectionChanged += (_, e) => { if (e.OldItems is not null) foreach (PlotSeriesEditor s in e.OldItems) s.PropertyChanged -= ChildChanged; if (e.NewItems is not null) foreach (PlotSeriesEditor s in e.NewItems) s.PropertyChanged += ChildChanged; Edited(); };
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(Name) or nameof(Title) or nameof(Subtitle) or nameof(ShowTitle) or nameof(ShowLegend) or nameof(LegendPosition) or nameof(ShowGrid) or nameof(ShowMinorGrid)) Edited(); };
    }
    public event EventHandler? EditedEvent;
    public PlotTypeDefinition? Saved { get; private set; }
    public string ConfigId { get; }
    public string Name { get; set => SetProperty(ref field, value); } = "";
    public string Title { get; set => SetProperty(ref field, value); } = "";
    public string Subtitle { get; set => SetProperty(ref field, value); } = "";
    public bool ShowTitle { get; set => SetProperty(ref field, value); }
    public bool ShowLegend { get; set => SetProperty(ref field, value); }
    public PlotLegendPosition LegendPosition { get; set => SetProperty(ref field, value); }
    public bool ShowGrid { get; set => SetProperty(ref field, value); }
    public bool ShowMinorGrid { get; set => SetProperty(ref field, value); }
    public bool IsDirty { get; private set => SetProperty(ref field, value); }
    public string Status => Saved is null ? "新建草稿" : IsDirty ? "未保存修改" : $"已保存 v{Saved.Revision}";
    public ObservableCollection<PlotAxisEditor> Axes { get; } = new();
    public ObservableCollection<PlotSeriesEditor> Series { get; } = new();
    public IEnumerable<PlotAxisEditor> XAxes => Axes.Where(a => a.Direction == PlotAxisDirection.X);
    public IEnumerable<PlotAxisEditor> YAxes => Axes.Where(a => a.Direction == PlotAxisDirection.Y);
    public string Summary => $"{XAxes.Count()} X 轴 · {YAxes.Count()} Y 轴 · {Series.Count} Series";
    public string Error => Axes.Select(a => a.Error).Concat(Series.Select(s => s.Error)).FirstOrDefault(e => e.Length > 0) ?? PlotConfigurationRules.Validate(Snapshot()) ?? "";
    private void ChildChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName is not (nameof(PlotAxisEditor.DisplayName) or nameof(PlotAxisEditor.PositionText))) Edited(); }
    private void Edited()
    {
        if (_restoring) return; IsDirty = true;
        foreach (var p in new[] { nameof(Status), nameof(Error), nameof(XAxes), nameof(YAxes), nameof(Summary) }) RaisePropertyChanged(p);
        EditedEvent?.Invoke(this, EventArgs.Empty);
    }
    public PlotTypeDefinition Snapshot() => new() { ConfigId = ConfigId, Name = Name, Revision = Saved?.Revision ?? 0, Title = Title, Subtitle = Subtitle, ShowTitle = ShowTitle, ShowLegend = ShowLegend, LegendPosition = LegendPosition, ShowGrid = ShowGrid, ShowMinorGrid = ShowMinorGrid, Axes = Axes.Select(a => a.Snapshot()).ToArray(), Series = Series.Select(s => s.Snapshot()).ToArray() };
    public void AcceptSaved(PlotTypeDefinition saved) { Saved = saved.Snapshot(); IsDirty = false; RaisePropertyChanged(nameof(Status)); }
    public void Restore(PlotTypeDefinition definition)
    {
        _restoring = true;
        foreach (var a in Axes) a.PropertyChanged -= ChildChanged; foreach (var s in Series) s.PropertyChanged -= ChildChanged;
        Axes.Clear(); Series.Clear(); Name = definition.Name; Title = definition.Title; Subtitle = definition.Subtitle; ShowTitle = definition.ShowTitle; ShowLegend = definition.ShowLegend; LegendPosition = definition.LegendPosition; ShowGrid = definition.ShowGrid; ShowMinorGrid = definition.ShowMinorGrid;
        foreach (var a in definition.Axes) { var item = new PlotAxisEditor(a); Axes.Add(item); item.PropertyChanged -= ChildChanged; item.PropertyChanged += ChildChanged; }
        foreach (var s in definition.Series) { var item = new PlotSeriesEditor(s); Series.Add(item); item.PropertyChanged -= ChildChanged; item.PropertyChanged += ChildChanged; }
        _restoring = false; IsDirty = false; foreach (var p in new[] { nameof(Status), nameof(Error), nameof(XAxes), nameof(YAxes), nameof(Summary) }) RaisePropertyChanged(p);
    }
    public IReadOnlyList<OperationCurveSeries> PreviewData()
    {
        foreach (var s in Series)
        {
            if (_previewSources.ContainsKey(s.SourceKey)) continue;
            var x = Axes.FirstOrDefault(a => a.Id == s.XAxisId)?.Snapshot(); var y = Axes.FirstOrDefault(a => a.Id == s.YAxisId)?.Snapshot(); if (x is null || y is null) continue;
            var xs = Enumerable.Range(0, 81).Select(i => x.Minimum + (x.Maximum - x.Minimum) * i / 80).ToArray();
            var ys = Enumerable.Range(0, 81).Select(i => { double t = i / 80d; return ConfigId == "SPECTRUM" ? -70 + 58 * Math.Exp(-Math.Pow((t - .5) / .09, 2)) : y.Minimum + (y.Maximum - y.Minimum) * (s.SourceKey == "power" ? Math.Max(0, (t - .16) * .96) : s.SourceKey == "voltage" ? (i == 0 ? 0 : .35 + .27 * Math.Sqrt(t) + .18 * t) : s.SourceKey == "reverseCurrent" ? .01 + .95 * (Math.Exp(5 * t) - 1) / (Math.Exp(5) - 1) : .48 + .3 * Math.Sin(t * 5.5)); }).ToArray();
            _previewSources[s.SourceKey] = new(s.Name, xs, ys) { SourceKey = s.SourceKey };
        }
        return Series.Select(s => s.SourceKey).Distinct().Where(_previewSources.ContainsKey).Select(k => _previewSources[k]).ToArray();
    }
}

public sealed record PlotChoice<T>(T Value, string Name);

public sealed class PlotUsageEditor(PlotUsage usage, string configId) : BindableBase
{
    public string Key => usage.Key;
    public string Name => usage.Name;
    public string DataHint => usage.DataHint;
    public string ConfigId { get; set => SetProperty(ref field, value); } = configId;
}
