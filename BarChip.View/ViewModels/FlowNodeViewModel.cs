using System.ComponentModel;
using System.Windows;
using BarChip.Flow;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class FlowParameterViewModel : BindableBase, IDataErrorInfo
{
    private readonly FlowNode _node;
    private readonly Action _changed;
    public FlowParameterDescriptor Descriptor { get; }
    public string Title => Descriptor.Metadata.Title;
    public string Description => Descriptor.Metadata.Description;
    public bool IsBoolean => Descriptor.IsBoolean;
    public bool IsEnum => Descriptor.IsEnum;
    public IReadOnlyList<string> Choices => Descriptor.Choices;
    public FlowParameterViewModel(FlowNode node, FlowParameterDescriptor descriptor, Action changed)
    { _node = node; Descriptor = descriptor; _changed = changed; }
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
    public bool BooleanValue { get => bool.TryParse(Value, out var result) && result; set => Value = value.ToString(); }
    public string Error => Descriptor.TryConvert(Value, out _, out var error) ? "" : error!;
    public string this[string columnName] => columnName == nameof(Value) ? Error : "";
}

public sealed class FlowPortViewModel(FlowNodeViewModel node, bool isInput) : BindableBase
{
    private Point _anchor;
    private bool _connected;
    public FlowNodeViewModel Node { get; } = node;
    public bool IsInput { get; } = isInput;
    public Point Anchor { get => _anchor; set => SetProperty(ref _anchor, value); }
    public bool IsConnected { get => _connected; set => SetProperty(ref _connected, value); }
}

public sealed class FlowConnectionViewModel : BindableBase
{
    private Point? _previewSource;
    private Point? _previewTarget;
    public FlowConnection Model { get; }
    public FlowPortViewModel Source { get; private set; }
    public FlowPortViewModel Target { get; private set; }
    public Point SourceAnchor => _previewSource ?? Source.Anchor;
    public Point TargetAnchor => _previewTarget ?? Target.Anchor;
    public FlowConnectionViewModel(FlowConnection model, FlowPortViewModel source, FlowPortViewModel target)
    {
        Model = model; Source = source; Target = target;
        ObserveAnchors();
    }
    private void ObserveAnchors()
    {
        PropertyChangedEventManager.AddHandler(Source, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        PropertyChangedEventManager.AddHandler(Target, AnchorChanged, nameof(FlowPortViewModel.Anchor));
    }
    private void AnchorChanged(object? sender, PropertyChangedEventArgs e)
    { RaisePropertyChanged(nameof(SourceAnchor)); RaisePropertyChanged(nameof(TargetAnchor)); }
    internal void SetEndpoints(FlowPortViewModel source, FlowPortViewModel target)
    {
        PropertyChangedEventManager.RemoveHandler(Source, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        PropertyChangedEventManager.RemoveHandler(Target, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        Source = source; Target = target; ObserveAnchors();
        RaisePropertyChanged(nameof(Source)); RaisePropertyChanged(nameof(Target)); ClearPreview();
    }
    internal void PreviewEndpoint(bool source, Point location)
    {
        if (source) _previewSource = location; else _previewTarget = location;
        AnchorChanged(null, new PropertyChangedEventArgs(null));
    }
    internal void ClearPreview()
    { _previewSource = _previewTarget = null; AnchorChanged(null, new PropertyChangedEventArgs(null)); }
}

public sealed class FlowNodeViewModel : BindableBase
{
    private readonly Action _changed;
    public FlowNode Model { get; }
    public FlowActionDescriptor? Descriptor { get; }
    public FlowPortViewModel Input { get; }
    public FlowPortViewModel Output { get; }
    public IReadOnlyList<FlowParameterViewModel> Parameters { get; }
    public bool HasInput => Model.Kind != FlowNodeKind.Start;
    public bool HasOutput => Model.Kind != FlowNodeKind.End;
    public bool IsAction => Model.Kind == FlowNodeKind.Action;
    public bool IsMissing => IsAction && Descriptor is null;
    public bool SupportsScript => Descriptor?.SupportsScript == true;
    public string Description => IsMissing ? $"找不到 Action：{Model.ActionId}。配置已保留，请恢复程序集或删除此节点。" : Descriptor?.Display ?? "流程边界节点";
    public string Glyph => Model.Kind switch
    {
        FlowNodeKind.Start => "\uE768", FlowNodeKind.End => "\uE71A",
        _ => FlowActionLibraryItem.IconGlyph(Descriptor?.Metadata.Icon)
    };
    public static IReadOnlyList<KeyValuePair<FlowExecutionMode, string>> Modes { get; } = new[]
    {
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.BuiltIn, "内置逻辑"),
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.Script, "C# 脚本")
    };
    public string ModeLabel => IsAction ? Mode == FlowExecutionMode.Script ? "C# 脚本" : "内置逻辑" : "流程边界";
    public FlowNodeViewModel(FlowNode model, FlowActionDescriptor? descriptor, Action changed)
    {
        Model = model; Descriptor = descriptor; _changed = changed;
        Model.Parameters ??= new();
        Input = new(this, true); Output = new(this, false);
        Parameters = descriptor?.Parameters.Select(p => new FlowParameterViewModel(model, p, changed)).ToArray()
            ?? Array.Empty<FlowParameterViewModel>();
    }
    public string Name
    {
        get => Model.Name;
        set { if (Model.Name == value) return; Model.Name = value; RaisePropertyChanged(); _changed(); }
    }
    public Point Location
    {
        get => new(Model.X, Model.Y);
        set
        {
            if (Location == value || !double.IsFinite(value.X) || !double.IsFinite(value.Y)) return;
            Model.X = value.X; Model.Y = value.Y; RaisePropertyChanged(); _changed();
        }
    }
    public FlowExecutionMode Mode
    {
        get => Model.Mode;
        set
        {
            if (Model.Mode == value) return;
            Model.Mode = value; RaisePropertyChanged(); RaisePropertyChanged(nameof(ModeLabel)); _changed();
        }
    }
    public string Script
    {
        get => Model.Script;
        set { if (Model.Script == value) return; Model.Script = value; RaisePropertyChanged(); _changed(); }
    }
    public double Width
    {
        get => double.IsFinite(Model.Width) ? Math.Clamp(Model.Width, 160, 720) : 192;
        set { if (!double.IsFinite(value)) return; value = Math.Clamp(value, 160, 720); if (Width == value) return; Model.Width = value; RaisePropertyChanged(); _changed(); }
    }
    public double Height
    {
        get => double.IsFinite(Model.Height) ? Math.Clamp(Model.Height, 76, 400) : 76;
        set { if (!double.IsFinite(value)) return; value = Math.Clamp(value, 76, 400); if (Height == value) return; Model.Height = value; RaisePropertyChanged(); _changed(); }
    }
}

public sealed class FlowActionLibraryItem(FlowActionDescriptor descriptor)
{
    public FlowActionDescriptor Descriptor { get; } = descriptor;
    public string Name => Descriptor.Name;
    public string Display => Descriptor.Display;
    public string Glyph => IconGlyph(Descriptor.Metadata.Icon);
    internal static string IconGlyph(string? icon) => icon switch { "Clock" => "\uE823", "Log" => "\uE8A5", _ => "\uE713" };
}
