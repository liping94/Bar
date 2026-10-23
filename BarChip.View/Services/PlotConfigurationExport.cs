using System.IO;
using BarChip.View.Models;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace BarChip.View.Services;

public static class PlotConfigurationExport
{
    public static async Task<bool> ExportAsync(PlotTypeLibrary library)
    {
        var dialog = new SaveFileDialog { Title = "导出曲线类型配置", FileName = "plot-types.json", Filter = "JSON 配置|*.json" };
        if (dialog.ShowDialog() != true) return false;
        await File.WriteAllTextAsync(dialog.FileName, JsonConvert.SerializeObject(library, Formatting.Indented));
        return true;
    }
}
