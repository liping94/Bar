using System.IO;
using BarChip.Flow.Operation;
using BarChip.View.Models;
using BarChip.View.Uc;
using ScottPlot;

namespace BarChip.View.Services.Plots;

/// <summary>将当前芯片的采集曲线离屏绘制为图像。</summary>
internal sealed class OperationChartImageExporter : IOperationChartImageExporter
{
    private static readonly Color Foreground = Color.FromHex("#30343B");
    private readonly Dictionary<string, PlotTypeDefinition> _typesByAction;

    internal OperationChartImageExporter(IReadOnlyList<PlotTypeDefinition> types)
    {
        _typesByAction = types.Select(type => type.Snapshot())
            .SelectMany(type => type.ActionIds.Select(actionId => (actionId, type)))
            .ToDictionary(entry => entry.actionId, entry => entry.type, StringComparer.Ordinal);
    }

    public void Save(string chartKey, IReadOnlyList<OperationCurveSeries> curves, string path, int width, int height, string format)
    {
        // 运行图表键以 ActionId 开头，节点、扫描轮次和点位区分同类型的采集实例。
        var separator = chartKey.IndexOf(':');
        var actionId = separator < 0 ? chartKey : chartKey[..separator];
        using var plot = new Plot();
        if (_typesByAction.TryGetValue(actionId, out var type))
        {
            new ConfiguredPlotRenderer().Draw(plot, type, curves, Colors.White, Foreground, resetRanges: true, showHeading: true);
        }
        else
        {
            DrawBasic(plot, curves);
        }
        SavePlot(plot, path, width, height, ImageFormats.FromFilename("image." + format));
    }

    /// <summary>按调用方选择的像素尺寸和编码保存，渲染成功后才替换目标文件。</summary>
    internal static void SavePlot(Plot plot, string path, int width, int height, ImageFormat format)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".{Guid.NewGuid():N}{Path.GetExtension(fullPath)}");
        try
        {
            plot.Save(temporary, width, height, format);
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static void DrawBasic(Plot plot, IReadOnlyList<OperationCurveSeries> curves)
    {
        plot.FigureBackground.Color = Colors.White;
        plot.DataBackground.Color = Colors.White;
        plot.Axes.Color(Foreground);
        plot.Grid.MajorLineColor = Foreground.WithAlpha(.14);
        plot.Legend.FontName = "Microsoft YaHei";
        foreach (var curve in curves)
        {
            var scatter = plot.Add.Scatter(curve.X, curve.Y);
            scatter.LegendText = curve.Name;
            scatter.LineWidth = 1.6f;
            scatter.MarkerSize = curve.X.Length == 1 ? 5 : 0;
            if (curve.RightAxis)
            {
                scatter.Axes.YAxis = plot.Axes.Right;
                plot.Axes.Right.IsVisible = true;
            }
        }
        if (curves.Count > 1) plot.ShowLegend();
        plot.Axes.AutoScale();
    }
}
