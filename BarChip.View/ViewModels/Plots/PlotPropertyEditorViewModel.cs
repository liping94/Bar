using System.ComponentModel;
using System.Globalization;
using BarChip.View.Models;

namespace BarChip.View.ViewModels.Plots;

public abstract class PlotPropertyEditorViewModel : Share.Localization.LocalizedBindableBase, IDataErrorInfo
{
    /// <summary>
    /// 错误信息。
    /// </summary>
    public abstract string Error { get; }
    public abstract string this[string name] { get; }
    /// <summary>
    /// 将数值转换为编辑器使用的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    protected static string N(double value) => value.ToString("G", CultureInfo.InvariantCulture);
    /// <summary>
    /// 将编辑器文本转换为数值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>解析后的坐标或样式数值。</returns>
    protected static double D(string value) => PlotConfigurationRules.Number(value, out var n) ? n : 0;
}
