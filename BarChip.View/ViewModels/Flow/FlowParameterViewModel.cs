using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using System.ComponentModel;

namespace BarChip.View.ViewModels.Flow;

public sealed class FlowParameterViewModel : Share.Localization.LocalizedBindableBase, IDataErrorInfo
{
    private readonly FlowNode _node;
    private readonly Action _changed;
    /// <summary>
    /// 类型或设备的元数据描述。
    /// </summary>
    public FlowParameterDescriptor Descriptor { get; }
    /// <summary>
    /// 标题。
    /// </summary>
    [Language.LocalizedProperty] public string Title => Language.LangService.Instance.TranslateDisplay(Descriptor.Metadata.Title);
    /// <summary>
    /// 描述信息。
    /// </summary>
    [Language.LocalizedProperty] public string Description => Language.LangService.Instance.TranslateDisplay(Descriptor.Metadata.Description);
    /// <summary>
    /// 是否为布尔类型。
    /// </summary>
    public bool IsBoolean => Descriptor.IsBoolean;
    /// <summary>
    /// 是否为枚举类型。
    /// </summary>
    public bool IsEnum => Descriptor.IsEnum;
    /// <summary>
    /// 可选项。
    /// </summary>
    public IReadOnlyList<string> Choices => Descriptor.Choices;
    /// <summary>
    /// 初始化 FlowParameterViewModel 实例。
    /// </summary>
    /// <param name="node">流程节点。</param>
    /// <param name="descriptor">类型或设备的元数据描述。</param>
    /// <param name="changed">状态变化后的回调。</param>
    public FlowParameterViewModel(FlowNode node, FlowParameterDescriptor descriptor, Action changed)
    { _node = node; Descriptor = descriptor; _changed = changed; }
    /// <summary>
    /// 当前值。
    /// </summary>
    public string? Value
    {
        get => _node.Parameters.TryGetValue(Descriptor.Key, out var value) ? value : Descriptor.DefaultText;
        set
        {
            if (Value == value) return;
            _node.Parameters[Descriptor.Key] = value;
            RaisePropertyChanged(); RaisePropertyChanged(nameof(BooleanValue)); RaisePropertyChanged(nameof(Error));
            _changed();
        }
    }
    /// <summary>
    /// 参数的布尔值。
    /// </summary>
    public bool BooleanValue { get => bool.TryParse(Value, out var result) && result; set => Value = value.ToString(); }
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error => Descriptor.TryConvert(Value, out _, out var error) ? "" : error!;
    public string this[string columnName] => columnName == nameof(Value) ? Error : "";
}
