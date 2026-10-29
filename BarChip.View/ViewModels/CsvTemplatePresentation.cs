using System.Collections.ObjectModel;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>
/// CSV 编辑选项的值和显示标签。
/// </summary>
/// <param name="value">当前值。</param>
/// <param name="label">显示标签或资源键。</param>
public sealed class CsvEditorOption(string value, string label) : BarChip.Share.Localization.LocalizedBindableBase
{
    public string Value { get; } = value;

    // 数字格式的选项对象不替换，切换语言只通知显示属性。
    [BarChip.Language.LocalizedProperty]
    public string Label => int.TryParse(Value, out var decimals)
        ? BarChip.Language.LangService.Instance.Format("CsvDecimalPlaces", decimals)
        : BarChip.Language.LangService.Instance.TranslateDisplay(label);

    /// <summary>
    /// 返回当前对象的显示文本。
    /// </summary>
    /// <returns>按当前格式生成的显示文本。</returns>
    public override string ToString() => Label;
}

/// <summary>
/// 初始化 CsvEditorChoice 实例。
/// </summary>
/// <param name="key">用于查找或绑定的键。</param>
/// <param name="change">修改模板定义的回调。</param>
public class CsvEditorChoice(string key, Action<string, bool> change) : BindableBase
{
    private bool _sync;
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; } = key;
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 详细信息。
    /// </summary>
    public string Detail { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 数值单位。
    /// </summary>
    public string Unit { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 提示信息的显示色调。
    /// </summary>
    public string Tone { get; private set => SetProperty(ref field, value); } = "common";
    /// <summary>
    /// 状态标记文本。
    /// </summary>
    public string Badge { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 当前选中项。
    /// </summary>
    public bool Selected { get; set { if (SetProperty(ref field, value) && !_sync) change(Key, value); } }
    /// <summary>
    /// 更新当前对象的显示或运行状态。
    /// </summary>
    /// <param name="label">显示标签。</param>
    /// <param name="detail">详细信息。</param>
    /// <param name="selected">当前选中项。</param>
    /// <param name="unit">数值单位。</param>
    /// <param name="tone">提示信息的显示色调。</param>
    /// <param name="badge">状态标记文本。</param>
    internal void Update(string label, string detail, bool selected, string unit = "", string tone = "common", string badge = "")
    {
        _sync = true;
        try { Label = label; Detail = detail; Unit = unit; Tone = tone; Badge = badge; Selected = selected; }
        finally { _sync = false; }
    }
}

/// <summary>
/// 初始化 CsvPreviewColumn 实例。
/// </summary>
/// <param name="key">用于查找或绑定的键。</param>
/// <param name="change">修改模板定义的回调。</param>
public sealed class CsvPreviewColumn(string key, Action<string, string> change) : BindableBase
{
    private bool _sync;
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; } = key;
    /// <summary>
    /// 分组。
    /// </summary>
    public string Group { get; internal set; } = "common";
    /// <summary>
    /// 测试指标。
    /// </summary>
    public string Metric { get; internal set; } = "";
    /// <summary>
    /// 提示信息的显示色调。
    /// </summary>
    public string Tone { get; internal set => SetProperty(ref field, value); } = "common";
    /// <summary>
    /// 测试条件。
    /// </summary>
    public string Condition { get; internal set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label { get; internal set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 绑定信息的显示文本。
    /// </summary>
    public string BindingText { get; internal set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error { get; internal set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 列标题。
    /// </summary>
    public string Header { get; set { if (SetProperty(ref field, value) && !_sync) change(Key, value); } } = "";
    /// <summary>
    /// 设置列标题。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    internal void SetHeader(string value) { _sync = true; try { Header = value; } finally { _sync = false; } }
}

public sealed class CsvPreviewGroup : BindableBase
{
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; init; } = "";
    /// <summary>
    /// 分组标识。
    /// </summary>
    public string GroupId { get; init; } = "common";
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 提示信息的显示色调。
    /// </summary>
    public string Tone { get; set => SetProperty(ref field, value); } = "common";
    /// <summary>
    /// 宽度。
    /// </summary>
    public double Width { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否允许向左移动。
    /// </summary>
    public bool CanMoveLeft { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否允许向右移动。
    /// </summary>
    public bool CanMoveRight { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否具有各列的表头和格式覆盖值。
    /// </summary>
    public bool HasOverrides { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 是否工位。
    /// </summary>
    public bool IsStation => GroupId != "common";
}
/// <summary>
/// CSV 文件说明区的预览行。
/// </summary>
/// <param name="Number">数值或序号。</param>
/// <param name="Label">显示标签。</param>
/// <param name="Value">当前值。</param>
/// <param name="Blank">说明区与数据表之间是否保留空行。</param>
public sealed record CsvPreviewInfoRow(int Number, string Label, string Value, bool Blank)
{
    /// <summary>
    /// 高度。
    /// </summary>
    public double Height => Blank ? 25 : 31;
}
/// <summary>
/// CSV 数据表的预览行。
/// </summary>
/// <param name="Number">数值或序号。</param>
/// <param name="Cells">按列顺序排列的单元格文本。</param>
/// <param name="Alternate">是否使用交替行背景。</param>
public sealed record CsvPreviewDataRow(int Number, IReadOnlyList<string> Cells, bool Alternate);
/// <summary>
/// CSV 字段的标签与显示色调。
/// </summary>
/// <param name="Label">显示标签。</param>
/// <param name="Tone">提示信息的显示色调。</param>
public sealed record CsvPreviewToken(string Label, string Tone);
/// <summary>
/// 文件说明行的编辑定位信息。
/// </summary>
/// <param name="Index">从零开始的索引。</param>
/// <param name="Label">显示标签。</param>
public sealed record CsvEditorNote(int Index, string Label);
/// <summary>
/// CSV 公共来源选择项。
/// </summary>
/// <param name="key">用于查找或绑定的键。</param>
/// <param name="label">已登记的来源标题。</param>
/// <param name="perChip">是否从当前芯片行取值。</param>
public sealed class CsvSourceChoice(string key, string label, bool perChip = false) : BarChip.Share.Localization.LocalizedBindableBase
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public bool PerChip { get; } = perChip;
    /// <summary>
    /// 界面说明文字。
    /// </summary>
    [BarChip.Language.LocalizedProperty]
    public string Display => BarChip.Language.LangService.Instance.TranslateDisplay(Label) + (Key == "@literal" ? "" : " · " + Key);
    /// <summary>
    /// 返回当前对象的显示文本。
    /// </summary>
    /// <returns>按当前格式生成的显示文本。</returns>
    public override string ToString() => Display;
}
/// <summary>
/// CSV 公共属性选择项。
/// </summary>
/// <param name="Path">属性访问路径。</param>
/// <param name="Label">显示标签。</param>
/// <param name="Value">当前值。</param>
public sealed record CsvPropertyChoice(string Path, string Label, string Value);
/// <summary>
/// 已登记公共字段的绑定与错误说明。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Label">显示标签。</param>
/// <param name="Binding">数据或设备绑定。</param>
/// <param name="Error">错误信息。</param>
public sealed record CsvManagedField(string Id, string Label, string Binding, string Error);
