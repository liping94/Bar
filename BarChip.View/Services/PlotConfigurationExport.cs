using System.IO;
using BarChip.View.Models;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace BarChip.View.Services;

public static class PlotConfigurationExport
{
    public static async Task<PlotTypeLibrary?> ReadImportAsync()
    {
        var dialog = new OpenFileDialog { Title = "导入曲线类型配置", Filter = "JSON 配置|*.json" };
        if (dialog.ShowDialog() != true) return null;
        if (new FileInfo(dialog.FileName).Length > 4 * 1024 * 1024) throw new InvalidDataException("配置文件不能超过 4 MB。");
        var json = Newtonsoft.Json.Linq.JObject.Parse(await File.ReadAllTextAsync(dialog.FileName));
        if (json["Version"] is null || json["Types"] is not Newtonsoft.Json.Linq.JArray)
            throw new InvalidDataException("请选择正式配置库导出的 Version / Types 格式文件。");
        if (json["Version"]?.Type != Newtonsoft.Json.Linq.JTokenType.Integer || (int?)json["Version"] != 3)
            throw new InvalidDataException("仅支持导入 Version 3 曲线配置库，旧版本配置已停用。");
        return json.ToObject<PlotTypeLibrary>() ?? throw new InvalidDataException("配置文件为空。");
    }
    public static async Task<bool> ExportAsync(PlotTypeLibrary library)
    {
        var dialog = new SaveFileDialog { Title = "导出曲线类型配置", FileName = "plot-types.json", Filter = "JSON 配置|*.json" };
        if (dialog.ShowDialog() != true) return false;
        await File.WriteAllTextAsync(dialog.FileName, JsonConvert.SerializeObject(library, Formatting.Indented));
        return true;
    }
}
