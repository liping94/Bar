using Prism.Mvvm;

namespace BarChip.View.ViewModels.Csv;

/// <summary>
/// 初始化 CsvPreviewColumnViewModel 实例。
/// </summary>
/// <param name="key">用于查找或绑定的键。</param>
/// <param name="change">修改模板定义的回调。</param>
public sealed class CsvPreviewColumnViewModel(string key, Action<string, string> change) : BindableBase
{
    private bool _sync;
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; } = key;
    public int Position { get; internal set => SetProperty(ref field, value); }
    public bool IsSelected { get; internal set => SetProperty(ref field, value); }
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
