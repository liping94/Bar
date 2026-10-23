using System.Globalization;
using System.Text.RegularExpressions;
using BarChip.Flow;

namespace BarChip.View.Models;

public enum PlotAxisDirection { X, Y }
public enum PlotAxisPosition { Bottom, Top, Left, Right }
public enum PlotLineStyle { Solid, Dash, Dot, DashDot }
public enum PlotMarker { None, Circle, Square, Diamond }
public enum PlotLegendPosition { TopLeft, TopRight, BottomLeft, BottomRight }

public sealed record PlotAxisDefinition
{
    public string Id { get; init; } = "x1";
    public PlotAxisDirection Direction { get; init; }
    public PlotAxisPosition Position { get; init; }
    public string Title { get; init; } = "X";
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
    public string ConfigId { get; init; } = "LIV";
    public string Name { get; init; } = "LIV 特性曲线";
    public long Revision { get; init; }
    public string Title { get; init; } = "LIV 特性曲线";
    public string Subtitle { get; init; } = "";
    public bool ShowTitle { get; init; }
    public bool ShowLegend { get; init; } = true;
    public PlotLegendPosition LegendPosition { get; init; }
    public bool ShowGrid { get; init; } = true;
    public bool ShowMinorGrid { get; init; }
    public PlotAxisDefinition[] Axes { get; init; } = [];
    public PlotSeriesDefinition[] Series { get; init; } = [];
    public PlotTypeDefinition Snapshot() => this with { Axes = Axes.Select(a => a with { }).ToArray(), Series = Series.Select(s => s with { }).ToArray() };
}

public sealed record PlotTypeLibrary
{
    public int Version { get; init; } = 1;
    public PlotTypeDefinition[] Types { get; init; } = [];
    public Dictionary<string, string> UsageBindings { get; init; } = new();
    public long BindingsRevision { get; init; }
}

/// <summary>实际业务图的数据契约；新增显示场景时在这里注册可用数据键。</summary>
public sealed record PlotUsage(string Key, string Name, string[] Sources)
{
    public static IReadOnlyList<PlotUsage> All { get; } =
    [new("LIV", "首页 LIV", ["power", "voltage"]), new("SPECTRUM", "首页光谱", ["intensity"]),
    new("IRVR","首页 IRVR",[OperationCurveSources.ReverseCurrent])];
    public string DataHint => Key switch
    {
       "LIV" => "power · 光功率 / voltage · 正向电压",
       "SPECTRUM" => "intensity · 光谱强度",
       "IRVR" => "reverseCurrent · 反向电流",
       _ => string.Join(" / ", Sources)
    };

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
        if (type.Axes is null || type.Series is null || type.Axes.Length > 100 || type.Series.Length > 100) return "每种类型最多支持 100 根轴和 100 条 Series。";
        if (type.Axes.Any(a => a is null) || type.Series.Any(s => s is null)) return "配置包含空项。";
        if (type.Axes.Select(a => a.Id).Distinct().Count() != type.Axes.Length || type.Series.Select(s => s.Id).Distinct().Count() != type.Series.Length) return "轴或 Series 的 ID 重复。";
        foreach (var a in type.Axes)
        {
            if (!ValidId(a.Id) || !Enum.IsDefined(a.Direction) || !Enum.IsDefined(a.Position) || (a.Direction == PlotAxisDirection.X ? a.Position is not (PlotAxisPosition.Bottom or PlotAxisPosition.Top) : a.Position is not (PlotAxisPosition.Left or PlotAxisPosition.Right))) return "坐标轴位置与方向不匹配。";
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
}

/// <summary>仅在用户选择新建模板时使用，不向配置库自动添加任何类型。</summary>
public static class PlotTypeTemplates
{
    public static PlotTypeDefinition Create(string id, string name, string template = "EMPTY")
    {
        if (template == "EMPTY") return new() { ConfigId = id, Name = name, Title = name };
        var x = new PlotAxisDefinition { Id = "x1", Title = "X", Direction = PlotAxisDirection.X, Position = PlotAxisPosition.Bottom };
        var y = new PlotAxisDefinition { Id = "y1", Title = "Y", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Left };
        var s = new PlotSeriesDefinition();
        if (template == "LIV") return new()
        {
            ConfigId = id,
            Name = name,
            Title = name,
            Subtitle = "电流扫描 · 光功率与正向电压",
            Axes = [x with { Title = "电流 (mA)", Maximum = 120 }, y with { Title = "光功率 (mW)", Maximum = 120, TickInterval = 30 }, y with { Id = "y2", Title = "正向电压 (V)", Position = PlotAxisPosition.Right, Color = "#69C7AD", Maximum = 3, TickInterval = .5, Grid = false }],
            Series = [s with { Name = "光功率", SourceKey = "power" }, s with { Id = "s2", Name = "正向电压", SourceKey = "voltage", YAxisId = "y2", Color = "#69C7AD" }]
        };
        if (template == "IRVR") return new()
        {
            ConfigId = id,
            Name = name,
            Title = name,
            Subtitle = "反向电压扫描 · 反向电流",
            Axes =
            [
                x with { Title = "反向电压 (V)", Maximum = 5, TickInterval = 1, TickFormat = "F1" },
                y with { Title = "反向电流 (μA)", Maximum = 3, TickInterval = .5, TickFormat = "F2", Color = "#69C7AD" }
            ],
            Series = [s with { Name = "反向电流", SourceKey = OperationCurveSources.ReverseCurrent, Color = "#69C7AD" }]
        };
        if (template == "SPECTRUM") return new() { ConfigId = id, Name = name, Title = name, Subtitle = "波长扫描 · 光谱强度", Axes = [x with { Title = "波长 (nm)", Minimum = 850, Maximum = 852, TickInterval = .5 }, y with { Title = "光强 (dBm)", Minimum = -80, Maximum = 0, Color = "#73C8E5" }], Series = [s with { Name = "光谱强度", SourceKey = "intensity", Color = "#73C8E5" }] };
        return new() { ConfigId = id, Name = name, Title = name, Subtitle = "通用示例数据 · 自定义坐标轴与 Series", Axes = [x, y], Series = [s with { Color = template == "SOA" ? "#E5B975" : "#73C8E5" }] };
    }
}
