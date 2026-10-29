using System.IO;
using BarChip.View.Models;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace BarChip.View.Services;

public static class PlotConfigurationExport
{
    /// <summary>
    /// 读取并校验导入的曲线配置文件。
    /// </summary>
    /// <returns>异步返回通过验证的导入曲线库；未选择文件时为 null。</returns>
    public static async Task<PlotTypeLibrary?> ReadImportAsync()
    {
        var dialog = new OpenFileDialog { Title = BarChip.Language.LangService.Instance.GetValue("UiImportChartTypes"), Filter = BarChip.Language.LangService.Instance.GetValue("UiJSONConfigurationJson") };
        if (dialog.ShowDialog() != true) return null;
        if (new FileInfo(dialog.FileName).Length > 4 * 1024 * 1024) throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiConfigurationFileCannotExceed4MB"));
        var json = Newtonsoft.Json.Linq.JObject.Parse(await File.ReadAllTextAsync(dialog.FileName));
        if (json["Version"] is null || json["Types"] is not Newtonsoft.Json.Linq.JArray)
            throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiSelectAVersionTypesFileExportedFromTheChart"));
        if (json["Version"]?.Type != Newtonsoft.Json.Linq.JTokenType.Integer || (int?)json["Version"] != 3)
            throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiOnlyVersion3ChartLibrariesCanBeImportedEarlier"));
        return json.ToObject<PlotTypeLibrary>() ?? throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiConfigurationFileIsEmpty"));
    }
    /// <summary>
    /// 将曲线类型配置保存到导出文件。
    /// </summary>
    /// <param name="library">配置库。</param>
    /// <returns>将曲线类型配置保存到导出文件是否成功。</returns>
    public static async Task<bool> ExportAsync(PlotTypeLibrary library)
    {
        var dialog = new SaveFileDialog { Title = BarChip.Language.LangService.Instance.GetValue("UiExportChartTypes"), FileName = "plot-types.json", Filter = BarChip.Language.LangService.Instance.GetValue("UiJSONConfigurationJson") };
        if (dialog.ShowDialog() != true) return false;
        await File.WriteAllTextAsync(dialog.FileName, JsonConvert.SerializeObject(library, Formatting.Indented));
        return true;
    }
}
