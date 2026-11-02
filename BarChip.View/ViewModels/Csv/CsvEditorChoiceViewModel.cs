using Prism.Mvvm;

namespace BarChip.View.ViewModels.Csv;

/// <summary>
/// 初始化 CsvEditorChoiceViewModel 实例。
/// </summary>
/// <param name="key">用于查找或绑定的键。</param>
/// <param name="change">修改模板定义的回调。</param>
public class CsvEditorChoiceViewModel(string key, Action<string, bool> change) : BindableBase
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
