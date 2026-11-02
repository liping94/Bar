namespace BarChip.View.ViewModels.Plots;

/// <summary>
/// 初始化 PlotActionChoiceViewModel 实例。
/// </summary>
/// <param name="id">稳定标识。</param>
/// <param name="name">名称。</param>
/// <param name="available">是否可用。</param>
/// <param name="associated">是否已关联。</param>
/// <param name="ownerName">所属对象名称。</param>
/// <param name="changed">状态变化后的回调。</param>
public sealed class PlotActionChoiceViewModel(string id, string name, bool available, bool associated,
    string ownerName, Action<PlotActionChoiceViewModel, bool> changed) : Share.Localization.LocalizedBindableBase
{
    private bool _setting;
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id { get; } = id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; } = name;
    /// <summary>
    /// 是否可用。
    /// </summary>
    public bool IsAvailable { get; } = available;
    /// <summary>
    /// 所属对象名称。
    /// </summary>
    public string OwnerName { get; } = ownerName;
    /// <summary>
    /// 是否已建立来源关联。
    /// </summary>
    public bool IsAssociated
    {
        get;
        set
        {
            if (!SetProperty(ref field, value) || _setting) return;
            changed(this, value);
            RaisePropertyChanged(nameof(IsEnabled));
            RaisePropertyChanged(nameof(Status));
        }
    } = associated;
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled => OwnerName.Length == 0 || IsAssociated;
    /// <summary>
    /// 状态说明。
    /// </summary>
    [Language.LocalizedProperty] public string Status => OwnerName.Length > 0 ? Language.LangService.Instance.Format("UiLinked0", OwnerName) : !IsAvailable ? Language.LangService.Instance.GetValue("UiAssemblyNotLoaded") : IsAssociated ? Language.LangService.Instance.GetValue("UiLinked") : Language.LangService.Instance.GetValue("UiAvailableToLink");

    /// <summary>
    /// 设置 Action 来源的关联和占用状态。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    public void SetAssociation(bool value)
    {
        _setting = true;
        IsAssociated = value;
        _setting = false;
        RaisePropertyChanged(nameof(IsEnabled));
        RaisePropertyChanged(nameof(Status));
    }
}
