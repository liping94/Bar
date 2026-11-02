using BarChip.Flow.Metadata;
using BarChip.View.Services.Flow;

namespace BarChip.View.ViewModels.Flow;

/// <summary>
/// 初始化 FlowActionLibraryItemViewModel 实例。
/// </summary>
/// <param name="descriptor">类型或设备的元数据描述。</param>
public sealed class FlowActionLibraryItemViewModel(FlowActionDescriptor descriptor) : Share.Localization.LocalizedBindableBase
{
    /// <summary>
    /// 类型或设备的元数据描述。
    /// </summary>
    public FlowActionDescriptor Descriptor { get; } = descriptor;
    /// <summary>
    /// 名称。
    /// </summary>
    [Language.LocalizedProperty] public string Name => Language.LangService.Instance.TranslateDisplay(Descriptor.Name);
    /// <summary>
    /// 界面说明文字。
    /// </summary>
    [Language.LocalizedProperty] public string Display => Language.LangService.Instance.TranslateDisplay(Descriptor.Display);
    /// <summary>
    /// 图标资源。
    /// </summary>
    public FlowActionIcon Icon => FlowActionIcon.For(Descriptor);
    /// <summary>
    /// 控件提示文字。
    /// </summary>
    [Language.LocalizedProperty] public string ToolTip => Language.LangService.Instance.Format("Ui0ClickForUsageDragOntoTheCanvasIn", Display) + (Icon.Warning is { } warning ? $"\n{warning}" : "");
}
