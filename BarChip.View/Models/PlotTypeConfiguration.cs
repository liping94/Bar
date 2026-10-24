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
    public string Id { get; init; } = "x1";
    public PlotAxisDirection Direction { get; init; }
    public PlotAxisPosition Position { get; init; }
    public string Title { get; init; } = "X";
    public PlotAxisTitleDisplay TitleDisplay { get; init; }
    public string Color { get; init; } = "#A6AEF5";
    public bool AutoRange { get; init; } = true;
    public double Minimum { get; init; }
    public double Maximum { get; init; } = 100;
    public bool AutomaticTicks { get; init; } = true;
    public double TickInterval { get; init; } = 20;
    public string TickFormat { get; init; } = "G5";
    public int MinorDivisions { get; init; }
    public bool ShowLabels { get; init; } = true;
    public bool Visible { get; init; } = true;
    public bool Grid { get; init; } = true;
}

public sealed record PlotSeriesDefinition
{
    public string Id { get; init; } = "s1";
    public string Name { get; init; } = "曲线 1";
    public string SourceKey { get; init; } = "curve1";
    public string XAxisId { get; init; } = "x1";
    public string YAxisId { get; init; } = "y1";
    public string Color { get; init; } = "#A6AEF5";
    public double Width { get; init; } = 2;
    public PlotLineStyle LineStyle { get; init; }
    public PlotMarker Marker { get; init; }
    public double Opacity { get; init; } = 1;
    public bool Visible { get; init; } = true;
}

/// <summary>共享的是参数值；轴对象、数据数组和运行视口始终属于各图表实例。</summary>
public sealed record PlotTypeDefinition
{
    public string ConfigId { get; init; } = "";
    public string Name { get; init; } = "";
    public long Revision { get; init; }
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public bool ShowTitle { get; init; }
    public bool ShowLegend { get; init; } = true;
    public PlotLegendPosition LegendPosition { get; init; }
    public bool ShowGrid { get; init; } = true;
    public bool ShowMinorGrid { get; init; }
    public PlotAxisDefinition[] Axes { get; init; } = [];
    public PlotSeriesDefinition[] Series { get; init; } = [];
    public string[] ActionIds { get; init; } = [];
    public bool ComparisonEnabled { get; init; } = true;
    public PlotTypeDefinition Snapshot() => this with
    {
        Axes = Axes.Select(a => a with { }).ToArray(),
        Series = Series.Select(s => s with { }).ToArray(),
        ActionIds = ActionIds?.ToArray() ?? []
    };
}

public sealed record PlotTypeLibrary
{
    public int Version { get; init; } = 3;
    public PlotTypeDefinition[] Types { get; init; } = [];
}

public static class PlotConfigurationRules
{
    public static readonly string[] TickFormats = ["G5", "F0", "F1", "F2", "F3", "E2"];
    public static bool ValidId(string? value) => value is not null && Regex.IsMatch(value, @"^[A-Za-z][A-Za-z0-9_.-]{0,63}$");
    public static bool ValidColor(string? value) => value is not null && Regex.IsMatch(value, "^#[0-9a-fA-F]{6}$");
    public static bool Number(string? text, out double value) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && Math.Abs(value) <= 1e12;
    public static string? Validate(PlotTypeDefinition? type)
    {
        if (type is null || !ValidId(type.ConfigId)) return "配置 ID 以字母开头，可使用字母、数字、点、下划线和连字符。";
        if (string.IsNullOrWhiteSpace(type.Name) || type.Name.Length > 60) return "类型名称不能为空，且不超过 60 字。";
        if (type.Title is null || type.Title.Length > 80 || type.Subtitle is null || type.Subtitle.Length > 100) return "图表标题或副标题过长。";
        if (!Enum.IsDefined(type.LegendPosition)) return "图例位置无效。";
        if (type.Axes is null || type.Series is null || type.ActionIds is null || type.Axes.Length > 100 || type.Series.Length > 100 || type.ActionIds.Length > 100) return "每种类型最多支持 100 根轴、100 条 Series 和 100 个图表 Key。";
        if (type.ActionIds.Any(id => !ValidId(id)) || type.ActionIds.Distinct(StringComparer.Ordinal).Count() != type.ActionIds.Length) return "图表 Key 无效或重复。";
        if (type.Axes.Any(a => a is null) || type.Series.Any(s => s is null)) return "配置包含空项。";
        if (type.Axes.Select(a => a.Id).Distinct().Count() != type.Axes.Length || type.Series.Select(s => s.Id).Distinct().Count() != type.Series.Length) return "轴或 Series 的 ID 重复。";
        foreach (var a in type.Axes)
        {
            if (!ValidId(a.Id) || !Enum.IsDefined(a.Direction) || !Enum.IsDefined(a.Position) || !Enum.IsDefined(a.TitleDisplay) || (a.Direction == PlotAxisDirection.X && a.TitleDisplay != PlotAxisTitleDisplay.AlongAxis) || (a.Direction == PlotAxisDirection.X ? a.Position is not (PlotAxisPosition.Bottom or PlotAxisPosition.Top) : a.Position is not (PlotAxisPosition.Left or PlotAxisPosition.Right))) return "坐标轴位置、标题显示方式或方向不匹配。";
            if (a.Title is null || a.Title.Length > 60 || !ValidColor(a.Color)) return "轴标题或颜色无效。";
            if (!double.IsFinite(a.Minimum) || !double.IsFinite(a.Maximum) || Math.Abs(a.Minimum) > 1e12 || Math.Abs(a.Maximum) > 1e12 || a.Minimum >= a.Maximum) return $"{a.Id.ToUpperInvariant()} 的最小值必须小于最大值。";
            if (!double.IsFinite(a.TickInterval) || a.TickInterval <= 0 || a.TickInterval > 1e12 || !TickFormats.Contains(a.TickFormat) || a.MinorDivisions is not (0 or 2 or 5 or 10)) return "刻度参数无效。";
        }
        foreach (var s in type.Series)
        {
            if (!ValidId(s.Id) || !ValidId(s.SourceKey) || string.IsNullOrWhiteSpace(s.Name) || s.Name.Length > 60) return "Series 名称或数据键无效。";
            if (!type.Axes.Any(a => a.Id == s.XAxisId && a.Direction == PlotAxisDirection.X) || !type.Axes.Any(a => a.Id == s.YAxisId && a.Direction == PlotAxisDirection.Y)) return $"{s.Name} 必须绑定有效的 X 轴和 Y 轴。";
            if (!ValidColor(s.Color) || !double.IsFinite(s.Width) || s.Width is < .5 or > 8 || !double.IsFinite(s.Opacity) || s.Opacity is < .1 or > 1 || !Enum.IsDefined(s.LineStyle) || !Enum.IsDefined(s.Marker)) return "Series 的颜色或线条样式无效。";
        }
        return null;
    }
    public static string? ValidateChartBindings(IEnumerable<PlotTypeDefinition> types)
    {
        var duplicate = types.SelectMany(type => type.ActionIds.Select(key => (Key: key, Type: type.Name)))
            .GroupBy(item => item.Key, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        return duplicate is null ? null : $"图表 Key {duplicate.Key} 已关联到多个曲线类型：{string.Join("、", duplicate.Select(item => item.Type))}。";
    }
}
