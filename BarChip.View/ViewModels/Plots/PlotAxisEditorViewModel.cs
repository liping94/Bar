using BarChip.View.Models;
using BarChip.View.Models.Plots;

namespace BarChip.View.ViewModels.Plots;

public sealed class PlotAxisEditorViewModel : PlotPropertyEditorViewModel
{
    /// <summary>
    /// 初始化 PlotAxisEditorViewModel 实例。
    /// </summary>
    /// <param name="axis">坐标轴。</param>
    public PlotAxisEditorViewModel(PlotAxisDefinition axis)
    {
        Id = axis.Id; Direction = axis.Direction; Title = axis.Title; TitleFontSize = N(axis.TitleFontSize); TitleDisplay = axis.TitleDisplay; Position = axis.Position; Color = axis.Color;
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
    /// 坐标轴标题字号文本，独立于刻度文字字号。
    /// </summary>
    public string TitleFontSize { get; set => SetProperty(ref field, value); }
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
    [Language.LocalizedProperty] public string PositionText => Position switch { PlotAxisPosition.Left => Language.LangService.Instance.GetValue("UiLeft"), PlotAxisPosition.Right => Language.LangService.Instance.GetValue("UiRight"), PlotAxisPosition.Top => Language.LangService.Instance.GetValue("UiTop"), _ => Language.LangService.Instance.GetValue("UiBottom") };
    /// <summary>
    /// 可选位置。
    /// </summary>
    [Language.LocalizedProperty] public IEnumerable<PlotChoice<PlotAxisPosition>> Positions => (Direction == PlotAxisDirection.X
        ? new[] { PlotAxisPosition.Bottom, PlotAxisPosition.Top } : new[] { PlotAxisPosition.Left, PlotAxisPosition.Right })
        .Select(p => new PlotChoice<PlotAxisPosition>(p, p switch { PlotAxisPosition.Left => Language.LangService.Instance.GetValue("UiLeft"), PlotAxisPosition.Right => Language.LangService.Instance.GetValue("UiRight"), PlotAxisPosition.Top => Language.LangService.Instance.GetValue("UiTop"), _ => Language.LangService.Instance.GetValue("UiBottom") }));
    public override string this[string name] => name switch
    {
        nameof(Title) when Title?.Length > 60 => Language.LangService.Instance.GetValue("UiTitleCannotExceed60Characters"),
        nameof(TitleFontSize) when !PlotConfigurationRules.Number(TitleFontSize, out var fontSize) || fontSize is < 6 or > 32 => Language.LangService.Instance.GetValue("UiAxisTitleFontSizeMustBeBetween6And32"),
        nameof(Color) when !PlotConfigurationRules.ValidColor(Color) => Language.LangService.Instance.GetValue("UiColorMustUseRRGGBBFormat"),
        nameof(Minimum) when !PlotConfigurationRules.Number(Minimum, out _) => Language.LangService.Instance.GetValue("CalInvalidNumber"),
        nameof(Maximum) when !PlotConfigurationRules.Number(Maximum, out _) => Language.LangService.Instance.GetValue("CalInvalidNumber"),
        nameof(Minimum) or nameof(Maximum) when D(Minimum) >= D(Maximum) => Language.LangService.Instance.GetValue("UiMinimumMustBeLessThanMaximum"),
        nameof(TickInterval) when !PlotConfigurationRules.Number(TickInterval, out var n) || n <= 0 => Language.LangService.Instance.GetValue("UiTickIntervalMustBeGreaterThan0"),
        _ => ""
    };
    /// <summary>
    /// 错误信息。
    /// </summary>
    public override string Error => new[] { nameof(Title), nameof(TitleFontSize), nameof(Color), nameof(Minimum), nameof(Maximum), nameof(TickInterval) }.Select(n => this[n]).FirstOrDefault(s => s.Length > 0) ?? "";
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public PlotAxisDefinition Snapshot() => new() { Id = Id, Direction = Direction, Position = Position, Title = Title, TitleFontSize = D(TitleFontSize), TitleDisplay = TitleDisplay, Color = Color, AutoRange = AutoRange, Minimum = D(Minimum), Maximum = D(Maximum), AutomaticTicks = AutomaticTicks, TickInterval = D(TickInterval), TickFormat = TickFormat, MinorDivisions = MinorDivisions, ShowLabels = ShowLabels, Visible = Visible, Grid = Grid };
}
