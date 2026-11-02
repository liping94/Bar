using System.ComponentModel;
using System.Globalization;
using BarChip.View.Conditions;

namespace BarChip.View.ViewModels.Evaluation;

public sealed class ClassificationRangeEditorViewModel : Share.Localization.LocalizedBindableBase, IDisposable
{
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public ClassificationRange Model { get; }
    private readonly Action _edited;
    private bool _writing;
    private string _min, _max;
    /// <summary>
    /// 初始化 ClassificationRangeEditorViewModel 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="edited">编辑发生后的回调。</param>
    public ClassificationRangeEditorViewModel(ClassificationRange model, Action edited)
    {
        Model = model; _edited = edited;
        _min = Format(model.Min); _max = Format(model.Max); model.PropertyChanged += OnChanged;
    }
    /// <summary>
    /// 下限值。
    /// </summary>
    public string Min { get => _min; set { if (SetProperty(ref _min, value)) Write(); } }
    /// <summary>
    /// 上限值。
    /// </summary>
    public string Max { get => _max; set { if (SetProperty(ref _max, value)) Write(); } }
    /// <summary>
    /// 当前配置是否无效。
    /// </summary>
    public bool IsInvalid => Model.Min is not double min || Model.Max is not double max || !double.IsFinite(min) || !double.IsFinite(max) || min >= max;
    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="number">数值或序号。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(double? number) => number?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    /// <summary>
    /// 将文本解析为配置或数值。
    /// </summary>
    /// <param name="text">文本内容。</param>
    /// <returns>解析后的可空数值。</returns>
    private static double? Parse(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) && double.IsFinite(value) ? value : null;
    /// <summary>
    /// 向指定目标写入数据。
    /// </summary>
    private void Write()
    {
        _writing = true;
        try { Model.Min = Parse(Min); Model.Max = Parse(Max); }
        finally { _writing = false; }
        RaisePropertyChanged(nameof(IsInvalid)); _edited();
    }
    /// <summary>
    /// 在属性变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_writing) return;
        _min = Format(Model.Min); _max = Format(Model.Max);
        RaisePropertyChanged(nameof(Min)); RaisePropertyChanged(nameof(Max)); RaisePropertyChanged(nameof(IsInvalid)); _edited();
    }
    /// <summary>
    /// 清除当前内容和选择状态。
    /// </summary>
    public void Clear()
    {
        _writing = true; Model.Min = Model.Max = null; _writing = false; _min = _max = "";
        RaisePropertyChanged(nameof(Min)); RaisePropertyChanged(nameof(Max)); RaisePropertyChanged(nameof(IsInvalid));
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() => Model.PropertyChanged -= OnChanged;
}
