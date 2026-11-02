namespace BarChip.View.ViewModels.Csv;

/// <summary>
/// CSV 编辑选项的值和显示标签。
/// </summary>
/// <param name="value">当前值。</param>
/// <param name="label">显示标签或资源键。</param>
public sealed class CsvEditorOptionViewModel(string value, string label) : Share.Localization.LocalizedBindableBase
{
    public string Value { get; } = value;

    // 数字格式的选项对象不替换，切换语言只通知显示属性。
    [Language.LocalizedProperty]
    public string Label => int.TryParse(Value, out var decimals)
        ? Language.LangService.Instance.Format("CsvDecimalPlaces", decimals)
        : Language.LangService.Instance.TranslateDisplay(label);

    /// <summary>
    /// 返回当前对象的显示文本。
    /// </summary>
    /// <returns>按当前格式生成的显示文本。</returns>
    public override string ToString() => Label;
}
