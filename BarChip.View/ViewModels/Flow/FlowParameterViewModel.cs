using BarChip.Flow.Configuration;
using BarChip.Flow.Metadata;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace BarChip.View.ViewModels.Flow;

public sealed class FlowParameterViewModel : Share.Localization.LocalizedBindableBase, IDataErrorInfo
{
    private readonly FlowNode _node;
    private readonly FlowActionDescriptor _actionDescriptor;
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
    [Language.LocalizedProperty]
    public string? Description => string.IsNullOrWhiteSpace(Descriptor.Metadata.Description)
        ? null : Language.LangService.Instance.TranslateDisplay(Descriptor.Metadata.Description);
    /// <summary>
    /// 是否为布尔类型。
    /// </summary>
    public bool IsBoolean => Descriptor.IsBoolean;
    /// <summary>
    /// 是否为枚举类型。
    /// </summary>
    public bool IsEnum => Descriptor.IsEnum || Descriptor.Metadata.OptionsSource is not null;
    /// <summary>是否以单选项呈现枚举。</summary>
    public bool IsRadioButtons => Descriptor.Metadata.RadioButtons;
    /// <summary>条件不满足时隐藏参数，值仍保留在节点配置中。</summary>
    public bool IsVisible
    {
        get
        {
            return _actionDescriptor.IsParameterVisible(Descriptor, _node);
        }
    }
    /// <summary>
    /// 可选项。
    /// </summary>
    private readonly ObservableCollection<FlowParameterChoice> _choices = new();
    private IReadOnlyList<KeyValuePair<string, string>> _availableChoices = Array.Empty<KeyValuePair<string, string>>();
    public ObservableCollection<FlowParameterChoice> Choices => _choices;

    public Func<IReadOnlyList<KeyValuePair<string, string>>>? ChoiceProvider { get; set; }
    public void RefreshChoices()
    {
        _availableChoices = Descriptor.Metadata.OptionsSource is not null
            ? ChoiceProvider?.Invoke() ?? Array.Empty<KeyValuePair<string, string>>()
            : Descriptor.Choices.Select(value => new KeyValuePair<string, string>(value, Descriptor.GetChoiceLabel(value))).ToArray();
        // 保留失效目标以便定位问题；刷新下拉列表不能把已保存的地址静默清空。
        var choices = _availableChoices.ToList();
        if (Descriptor.Metadata.OptionsSource is not null && Value is { Length: > 0 } saved && !choices.Any(c => c.Key == saved))
            choices.Add(new(saved, $"已失效：{saved}"));
        // 保持 ItemsSource 和当前选项的对象身份，避免 ComboBox 刷新时回写空选中值。
        foreach (var choice in choices)
        {
            var existing = _choices.FirstOrDefault(c => c.Key == choice.Key);
            if (existing is null) _choices.Add(new(choice.Key, choice.Value, choice.Key == Value, SelectChoice));
            else
            {
                existing.Value = choice.Value;
                existing.SetSelected(choice.Key == Value);
            }
        }
        foreach (var removed in _choices.Where(c => !choices.Any(next => next.Key == c.Key)).ToArray()) _choices.Remove(removed);
        RaisePropertyChanged(nameof(Error));
        RaisePropertyChanged(nameof(Value));
    }
    /// <summary>刷新依赖可见性和枚举选中状态。</summary>
    public void RefreshState()
    {
        RaisePropertyChanged(nameof(IsVisible));
        foreach (var choice in _choices) choice.SetSelected(choice.Key == Value);
    }

    private void SelectChoice(string key) => Value = key;
    /// <summary>
    /// 初始化 FlowParameterViewModel 实例。
    /// </summary>
    /// <param name="node">流程节点。</param>
    /// <param name="descriptor">类型或设备的元数据描述。</param>
    /// <param name="changed">状态变化后的回调。</param>
    public FlowParameterViewModel(FlowNode node, FlowActionDescriptor actionDescriptor, FlowParameterDescriptor descriptor, Action changed)
    { _node = node; _actionDescriptor = actionDescriptor; Descriptor = descriptor; _changed = changed; RefreshChoices(); }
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
            foreach (var choice in _choices) choice.SetSelected(choice.Key == value);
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
    public string Error => !Descriptor.TryConvert(Value, out _, out var error) ? error!
        : Descriptor.Metadata.OptionsSource is not null && !_availableChoices.Any(c => c.Key == Value) ? "所选项不存在，请重新选择。" : "";
    public string this[string columnName] => columnName == nameof(Value) ? Error : "";
}

/// <summary>参数选项用稳定键保存，并可刷新显示标签或选中状态。</summary>
public sealed class FlowParameterChoice(string key, string value, bool isSelected, Action<string> select) : Prism.Mvvm.BindableBase
{
    private string _value = value;
    private bool _isSelected = isSelected;
    public string Key { get; } = key;
    public string Value { get => _value; set => SetProperty(ref _value, value); }
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value) || !value) return;
            select(Key);
        }
    }

    internal void SetSelected(bool value) => SetProperty(ref _isSelected, value, nameof(IsSelected));
}
