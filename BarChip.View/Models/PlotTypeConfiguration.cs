using System.Globalization;
using System.Text.RegularExpressions;

namespace BarChip.View.Models;

public enum PlotAxisDirection { X, Y }
public enum PlotAxisPosition { Bottom, Top, Left, Right }
public enum PlotAxisTitleDisplay { AlongAxis, HorizontalAbove }
public enum PlotLineStyle { Solid, Dash, Dot, DashDot }
public enum PlotMarker { None, Circle, Square, Diamond }
public enum PlotLegendPosition { TopLeft, TopRight, BottomLeft, BottomRight }

public sealed record PlotAxisDefinition
{
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; init; } = "x1";
    /// <summary>
    /// 坐标轴方向。
    /// </summary>
    public PlotAxisDirection Direction { get; init; }
    /// <summary>
    /// 坐标轴位置。
    /// </summary>
    public PlotAxisPosition Position { get; init; }
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; init; } = "X";
    /// <summary>
    /// 坐标轴标题字号（像素），独立于刻度文字字号。
    /// </summary>
    public double TitleFontSize { get; init; } = 12;
    /// <summary>
    /// 坐标轴标题的显示方式。
    /// </summary>
    public PlotAxisTitleDisplay TitleDisplay { get; init; }
    /// <summary>
    /// 颜色。
    /// </summary>
    public string Color { get; init; } = "#A6AEF5";
    /// <summary>
    /// 是否自动计算坐标轴范围。
    /// </summary>
    public bool AutoRange { get; init; } = true;
    /// <summary>
    /// 范围下限。
    /// </summary>
    public double Minimum { get; init; }
    /// <summary>
    /// 范围上限。
    /// </summary>
    public double Maximum { get; init; } = 100;
    /// <summary>
    /// 是否自动计算刻度。
    /// </summary>
    public bool AutomaticTicks { get; init; } = true;
    /// <summary>
    /// 主刻度间隔。
    /// </summary>
    public double TickInterval { get; init; } = 20;
    /// <summary>
    /// 刻度数字的格式字符串。
    /// </summary>
    public string TickFormat { get; init; } = "G5";
    /// <summary>
    /// 主刻度之间的次刻度分段数。
    /// </summary>
    public int MinorDivisions { get; init; }
    /// <summary>
    /// 是否显示刻度标签。
    /// </summary>
    public bool ShowLabels { get; init; } = true;
    /// <summary>
    /// 是否可见。
    /// </summary>
    public bool Visible { get; init; } = true;
    /// <summary>
    /// 是否显示网格线。
    /// </summary>
    public bool Grid { get; init; } = true;
}

public sealed record PlotSeriesDefinition
{
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; init; } = "s1";
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; init; } = Language.LangService.Instance.GetValue("UiChart1");
    /// <summary>
    /// 曲线数值通道的数据键，用于匹配 Series 配置。
    /// </summary>
    public string SourceKey { get; init; } = "curve1";
    /// <summary>
    /// 曲线关联的横轴标识。
    /// </summary>
    public string XAxisId { get; init; } = "x1";
    /// <summary>
    /// 曲线关联的纵轴标识。
    /// </summary>
    public string YAxisId { get; init; } = "y1";
    /// <summary>
    /// 颜色。
    /// </summary>
    public string Color { get; init; } = "#A6AEF5";
    /// <summary>
    /// 曲线线宽。
    /// </summary>
    public double Width { get; init; } = 2;
    /// <summary>
    /// 曲线线型。
    /// </summary>
    public PlotLineStyle LineStyle { get; init; }
    /// <summary>
    /// 数据点标记形状。
    /// </summary>
    public PlotMarker Marker { get; init; }
    /// <summary>
    /// 不透明度，取值范围为 0 至 1。
    /// </summary>
    public double Opacity { get; init; } = 1;
    /// <summary>
    /// 是否可见。
    /// </summary>
    public bool Visible { get; init; } = true;
}

/// <summary>同一测量点的叠加曲线共用这些覆盖项，空值沿用自动配色或 Series 设置。</summary>
public sealed record PlotOverlapPointStyle
{
    public string? Color { get; init; }
    public bool IsVisible { get; init; } = true;
    public PlotLineStyle? LineStyle { get; init; }
    public double? LineWidth { get; init; }
}

/// <summary>
/// 共享的是参数值；轴对象、数据数组和运行视口始终属于各图表实例。
/// </summary>
public sealed record PlotTypeDefinition
{
    /// <summary>
    /// 曲线类型的稳定配置标识。
    /// </summary>
    public string ConfigId { get; init; } = "";
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; init; } = "";
    /// <summary>
    /// 曲线类型的保存修订号，用于检测版本冲突。
    /// </summary>
    public long Revision { get; init; }
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; init; } = "";
    /// <summary>
    /// 副标题。
    /// </summary>
    public string Subtitle { get; init; } = "";
    /// <summary>
    /// 是否显示标题。
    /// </summary>
    public bool ShowTitle { get; init; }
    /// <summary>
    /// 是否显示图例。
    /// </summary>
    public bool ShowLegend { get; init; } = true;
    /// <summary>
    /// 图例位置。
    /// </summary>
    public PlotLegendPosition LegendPosition { get; init; }
    /// <summary>是否显示叠加图的点位图例。</summary>
    public bool ShowOverlapLegend { get; init; } = true;
    /// <summary>叠加图的点位图例位置。</summary>
    public PlotLegendPosition OverlapLegendPosition { get; init; } = PlotLegendPosition.BottomRight;
    /// <summary>
    /// 同侧 Y 轴的最小水平间距（像素）；0 表示按标题和刻度自动布局。
    /// </summary>
    public double YAxisSpacing { get; init; }
    /// <summary>
    /// 是否显示主网格线。
    /// </summary>
    public bool ShowGrid { get; init; } = true;
    /// <summary>
    /// 是否显示次网格线。
    /// </summary>
    public bool ShowMinorGrid { get; init; }
    /// <summary>
    /// 坐标轴配置集合。
    /// </summary>
    public PlotAxisDefinition[] Axes { get; init; } = [];
    /// <summary>
    /// 曲线系列配置集合。
    /// </summary>
    public PlotSeriesDefinition[] Series { get; init; } = [];
    /// <summary>叠加图的曲线设置，按当前工位的测量点 ID 保存。</summary>
    public Dictionary<Guid, PlotOverlapPointStyle> OverlapPointStyles { get; init; } = new();
    /// <summary>
    /// 与此曲线类型关联的 Action 目录键集合。
    /// </summary>
    public string[] ActionIds { get; init; } = [];
    /// <summary>
    /// 是否允许参与曲线对比。
    /// </summary>
    public bool ComparisonEnabled { get; init; } = true;
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public PlotTypeDefinition Snapshot() => this with
    {
        Axes = Axes.Select(a => a with { }).ToArray(),
        Series = Series.Select(s => s with { }).ToArray(),
        OverlapPointStyles = new(OverlapPointStyles),
        ActionIds = ActionIds?.ToArray() ?? []
    };
}

public sealed record PlotTypeLibrary
{
    /// <summary>
    /// 数据或组件版本。
    /// </summary>
    public int Version { get; init; } = 3;
    /// <summary>
    /// 类型集合。
    /// </summary>
    public PlotTypeDefinition[] Types { get; init; } = [];
}

public static class PlotConfigurationRules
{
    public static readonly string[] TickFormats = ["G5", "F0", "F1", "F2", "F3", "E2"];
    /// <summary>
    /// 判断标识是否符合配置键的格式要求。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>标识是否符合配置键的格式要求的判断结果。</returns>
    public static bool ValidId(string? value) => value is not null && Regex.IsMatch(value, @"^[A-Za-z][A-Za-z0-9_.-]{0,63}$");
    /// <summary>
    /// 判断颜色是否为有效的十六进制颜色值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>颜色是否为有效的十六进制颜色值的判断结果。</returns>
    public static bool ValidColor(string? value) => value is not null && Regex.IsMatch(value, "^#[0-9a-fA-F]{6}$");
    internal static bool ValidOverlapPointStyle(PlotOverlapPointStyle? style) => style is not null
        && (style.Color is null || ValidColor(style.Color))
        && (style.LineStyle is not { } pattern || Enum.IsDefined(pattern))
        && (style.LineWidth is not { } width || double.IsFinite(width) && width is >= .5 and <= 8);
    /// <summary>
    /// 解析并检查输入的数值。
    /// </summary>
    /// <param name="text">文本内容。</param>
    /// <param name="value">待处理的值。</param>
    /// <returns>解析并检查输入的数值是否成功。</returns>
    public static bool Number(string? text, out double value) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && Math.Abs(value) <= 1e12;
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>验证失败的原因；验证通过时为 null。</returns>
    public static string? Validate(PlotTypeDefinition? type)
    {
        if (type is null || !ValidId(type.ConfigId)) return Language.LangService.Instance.GetValue("UiConfigurationIDsMustStartWithALetterAndContain");
        if (string.IsNullOrWhiteSpace(type.Name) || type.Name.Length > 60) return Language.LangService.Instance.GetValue("UiTypeNameIsRequiredAndCannotExceed60Characters");
        if (type.Title is null || type.Title.Length > 80 || type.Subtitle is null || type.Subtitle.Length > 100) return Language.LangService.Instance.GetValue("UiChartTitleOrSubtitleIsTooLong");
        if (!Enum.IsDefined(type.LegendPosition) || !Enum.IsDefined(type.OverlapLegendPosition)) return Language.LangService.Instance.GetValue("UiInvalidLegendPosition");
        if (!double.IsFinite(type.YAxisSpacing) || type.YAxisSpacing is < 0 or > 200) return Language.LangService.Instance.GetValue("UiYAxisSpacingMustBeBetween0And200");
        if (type.Axes is null || type.Series is null || type.ActionIds is null || type.Axes.Length > 100 || type.Series.Length > 100 || type.ActionIds.Length > 100) return Language.LangService.Instance.GetValue("UiEachTypeSupportsUpTo100Axes100Series");
        if (type.OverlapPointStyles is null || type.OverlapPointStyles.Any(entry => entry.Key == Guid.Empty || !ValidOverlapPointStyle(entry.Value)))
            return Language.LangService.Instance.GetValue("UiInvalidOverlapPointStyle");
        if (type.ActionIds.Any(id => !ValidId(id)) || type.ActionIds.Distinct(StringComparer.Ordinal).Count() != type.ActionIds.Length) return Language.LangService.Instance.GetValue("UiInvalidOrDuplicateChartKey");
        if (type.Axes.Any(a => a is null) || type.Series.Any(s => s is null)) return Language.LangService.Instance.GetValue("UiConfigurationContainsEmptyEntries");
        if (type.Axes.Select(a => a.Id).Distinct().Count() != type.Axes.Length || type.Series.Select(s => s.Id).Distinct().Count() != type.Series.Length) return Language.LangService.Instance.GetValue("UiDuplicateAxisOrSeriesID");
        foreach (var a in type.Axes)
        {
            if (!ValidId(a.Id) || !Enum.IsDefined(a.Direction) || !Enum.IsDefined(a.Position) || !Enum.IsDefined(a.TitleDisplay) || (a.Direction == PlotAxisDirection.X && a.TitleDisplay != PlotAxisTitleDisplay.AlongAxis) || (a.Direction == PlotAxisDirection.X ? a.Position is not (PlotAxisPosition.Bottom or PlotAxisPosition.Top) : a.Position is not (PlotAxisPosition.Left or PlotAxisPosition.Right))) return Language.LangService.Instance.GetValue("UiAxisPositionTitleDisplayOrDirectionDoesNotMatch");
            if (a.Title is null || a.Title.Length > 60 || !ValidColor(a.Color)) return Language.LangService.Instance.GetValue("UiInvalidAxisTitleOrColor");
            if (!double.IsFinite(a.TitleFontSize) || a.TitleFontSize is < 6 or > 32) return Language.LangService.Instance.GetValue("UiAxisTitleFontSizeMustBeBetween6And32");
            if (!double.IsFinite(a.Minimum) || !double.IsFinite(a.Maximum) || Math.Abs(a.Minimum) > 1e12 || Math.Abs(a.Maximum) > 1e12 || a.Minimum >= a.Maximum) return Language.LangService.Instance.Format("Ui0MinimumMustBeLessThanMaximum", a.Id.ToUpperInvariant());
            if (!double.IsFinite(a.TickInterval) || a.TickInterval <= 0 || a.TickInterval > 1e12 || !TickFormats.Contains(a.TickFormat) || a.MinorDivisions is not (0 or 2 or 5 or 10)) return Language.LangService.Instance.GetValue("UiInvalidTickSettings");
        }
        foreach (var s in type.Series)
        {
            if (!ValidId(s.Id) || !ValidId(s.SourceKey) || string.IsNullOrWhiteSpace(s.Name) || s.Name.Length > 60) return Language.LangService.Instance.GetValue("UiInvalidSeriesNameOrDataKey");
            if (!type.Axes.Any(a => a.Id == s.XAxisId && a.Direction == PlotAxisDirection.X) || !type.Axes.Any(a => a.Id == s.YAxisId && a.Direction == PlotAxisDirection.Y)) return Language.LangService.Instance.Format("Ui0MustBindToValidXAndYAxes", s.Name);
            if (!ValidColor(s.Color) || !double.IsFinite(s.Width) || s.Width is < .5 or > 8 || !double.IsFinite(s.Opacity) || s.Opacity is < .1 or > 1 || !Enum.IsDefined(s.LineStyle) || !Enum.IsDefined(s.Marker)) return Language.LangService.Instance.GetValue("UiInvalidSeriesColorOrLineStyle");
        }
        return null;
    }
    /// <summary>
    /// 检查同一 Action 来源是否关联到多个曲线类型。
    /// </summary>
    /// <param name="types">类型集合。</param>
    /// <returns>验证失败的原因；验证通过时为 null。</returns>
    public static string? ValidateChartBindings(IEnumerable<PlotTypeDefinition> types)
    {
        var duplicate = types.SelectMany(type => type.ActionIds.Select(key => (Key: key, Type: type.Name)))
            .GroupBy(item => item.Key, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        return duplicate is null ? null : Language.LangService.Instance.Format("UiChartKey0IsLinkedToMultipleChartTypes", duplicate.Key, string.Join("、", duplicate.Select(item => item.Type)));
    }
}
