using BarChip.Flow;
using BarChip.View.Models;

namespace BarChip.View.Tests;

internal static class PlotTestFixtures
{
    public static PlotTypeDefinition Create(string id, string name, string kind = "LIV")
    {
        var x = new PlotAxisDefinition { Id = "x1", Title = "X", Direction = PlotAxisDirection.X, Position = PlotAxisPosition.Bottom };
        var y = new PlotAxisDefinition { Id = "y1", Title = "Y", Direction = PlotAxisDirection.Y, Position = PlotAxisPosition.Left };
        var series = new PlotSeriesDefinition();
        return kind switch
        {
            "EMPTY" => new() { ConfigId = id, Name = name, Title = name },
            "IRVR" => new()
            {
                ConfigId = id, Name = name, Title = name, Subtitle = "反向电压扫描 · 反向电流",
                Axes = [x with { Title = "反向电压 (V)", Maximum = 5 }, y with { Title = "反向电流 (μA)", Maximum = 3, Color = "#69C7AD" }],
                Series = [series with { Name = "反向电流", SourceKey = OperationCurveSources.ReverseCurrent, Color = "#69C7AD" }]
            },
            "SPECTRUM" => new()
            {
                ConfigId = id, Name = name, Title = name, Subtitle = "波长扫描 · 光谱强度",
                Axes = [x with { Title = "波长 (nm)", Minimum = 850, Maximum = 852 }, y with { Title = "光强 (dBm)", Minimum = -80, Maximum = 0, Color = "#73C8E5" }],
                Series = [series with { Name = "光谱强度", SourceKey = "intensity", Color = "#73C8E5" }]
            },
            "LIV" => new()
            {
                ConfigId = id, Name = name, Title = name, Subtitle = "电流扫描 · 光功率与正向电压",
                Axes = [x with { Title = "电流 (mA)", Maximum = 120 }, y with { Title = "光功率 (mW)", Maximum = 120 },
                    y with { Id = "y2", Title = "正向电压 (V)", Position = PlotAxisPosition.Right, Color = "#69C7AD", Maximum = 3, Grid = false }],
                Series = [series with { Name = "光功率", SourceKey = "power" }, series with { Id = "s2", Name = "正向电压", SourceKey = "voltage", YAxisId = "y2", Color = "#69C7AD" }]
            },
            _ => new()
            {
                ConfigId = id, Name = name, Title = name,
                Axes = [x, y], Series = [series with { Name = "曲线", SourceKey = "curve1" }]
            }
        };
    }
}
