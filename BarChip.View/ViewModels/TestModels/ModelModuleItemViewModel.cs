using BarChip.View.Store;

namespace BarChip.View.ViewModels.TestModels;

/// <summary>
/// 初始化 ModelModuleItemViewModel 实例。
/// </summary>
/// <param name="module">参与型号复制的配置模块。</param>
/// <param name="title">标题。</param>
/// <param name="description">描述信息。</param>
/// <param name="changed">状态变化后的回调。</param>
public sealed class ModelModuleItemViewModel(ModelCopyModule module, string title, string description, Action<ModelModuleItemViewModel> changed) : Share.Localization.LocalizedBindableBase
{
    /// <summary>
    /// 参与型号复制的配置模块。
    /// </summary>
    public ModelCopyModule Module { get; } = module;
    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; } = title;
    /// <summary>
    /// 描述信息。
    /// </summary>
    public string Description { get; } = description;
    /// <summary>
    /// 是否可用。
    /// </summary>
    public bool IsAvailable { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
    /// <summary>
    /// 是否为必填项。
    /// </summary>
    public bool IsRequired { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(CanSelect)); } }
    /// <summary>
    /// 是否允许选择。
    /// </summary>
    public bool CanSelect => IsAvailable && !IsRequired;
    /// <summary>
    /// 是否选中。
    /// </summary>
    public bool IsSelected { get; set { if (SetProperty(ref field, value)) changed(this); } }
}
