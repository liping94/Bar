using BarChip.View.Models;

namespace BarChip.View.ViewModels.Plots;

public sealed class PlotSeriesEditorViewModel : PlotPropertyEditorViewModel
{
    /// <summary>
    /// 初始化 PlotSeriesEditorViewModel 实例。
    /// </summary>
    /// <param name="s">当前处理的条目。</param>
    public PlotSeriesEditorViewModel(PlotSeriesDefinition s)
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
        nameof(Name) when string.IsNullOrWhiteSpace(Name) || Name.Length > 60 => Language.LangService.Instance.GetValue("UiEnterANameWith160Characters"),
        nameof(SourceKey) when !PlotConfigurationRules.ValidId(SourceKey) => Language.LangService.Instance.GetValue("UiDataKeysMustStartWithALetterAndContain"),
        nameof(Color) when !PlotConfigurationRules.ValidColor(Color) => Language.LangService.Instance.GetValue("UiColorMustUseRRGGBBFormat"),
        nameof(Width) when !PlotConfigurationRules.Number(Width, out var n) || n < .5 || n > 8 => Language.LangService.Instance.GetValue("UiLineWidthMustBeBetween05And8"),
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
