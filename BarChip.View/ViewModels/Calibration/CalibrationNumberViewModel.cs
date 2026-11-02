using System.Globalization;
using Prism.Mvvm;

namespace BarChip.View.ViewModels.Calibration;

public sealed class CalibrationNumberViewModel : BindableBase
{
    private string _text, _original;
    private readonly Action _changed;
    /// <summary>
    /// 初始化 CalibrationNumberViewModel 实例。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="labelKey">显示标签键。</param>
    /// <param name="unit">数值单位。</param>
    /// <param name="value">待处理的值。</param>
    /// <param name="optional">是否为可选项。</param>
    /// <param name="changed">状态变化后的回调。</param>
    internal CalibrationNumberViewModel(string key, string labelKey, string unit, double? value, bool optional, Action changed)
    {
        Key = key; LabelKey = labelKey; Unit = unit; Optional = optional; _changed = changed;
        _text = _original = Format(value);
    }
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; }
    /// <summary>
    /// 显示标签键。
    /// </summary>
    public string LabelKey { get; }
    /// <summary>
    /// 数值单位。
    /// </summary>
    public string Unit { get; }
    /// <summary>
    /// 是否为可选项。
    /// </summary>
    public bool Optional { get; }
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled { get; internal set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 文本内容。
    /// </summary>
    public string Text
    {
        get => _text;
        set { if (SetProperty(ref _text, value)) { RaisePropertyChanged(nameof(IsInvalid)); _changed(); } }
    }
    /// <summary>
    /// 当前值。
    /// </summary>
    public double? Value => double.TryParse(Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
        && double.IsFinite(value) ? value : null;
    /// <summary>
    /// 当前配置是否无效。
    /// </summary>
    public bool IsInvalid => !(Optional && string.IsNullOrWhiteSpace(Text)) && Value is null;
    /// <summary>
    /// 是否存在未保存的修改。
    /// </summary>
    public bool IsDirty => Text != _original;
    /// <summary>
    /// 接受编辑结果并更新保存基线。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    internal void Accept(double? value) { _original = Format(value); Text = _original; }
    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    internal static string Format(double? value) => value?.ToString("G", CultureInfo.CurrentCulture) ?? "";
}
