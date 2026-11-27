using BarChip.Flow.Metadata;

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
    [Language.LocalizedProperty] public string Display => Describe(Descriptor);
    /// <summary>
    /// 图标资源。
    /// </summary>
    public FlowActionIconSource Icon => FlowActionIconSource.For(Descriptor);
    /// <summary>
    /// 控件提示文字。
    /// </summary>
    [Language.LocalizedProperty] public string ToolTip => Language.LangService.Instance.Format("Ui0ClickForUsageDragOntoTheCanvasIn", Display);

    internal static string Describe(FlowActionDescriptor descriptor)
    {
        var language = Language.LangService.Instance;
        var display = language.TranslateDisplay(descriptor.Display);
        return descriptor.Metadata.Availability switch
        {
            FlowEngine.FlowActionAvailability.Demonstration => language.Format("UiFlowActionSimulated", display),
            FlowEngine.FlowActionAvailability.Unimplemented => language.Format("UiFlowActionUnavailable", display),
            _ => display
        };
    }
}
