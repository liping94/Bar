using System.ComponentModel;
using System.Windows;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.View.Services;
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
    private FlowNodeRunState _runState;
    public FlowNodeRunState RunState
    {
        get => _runState;
        set { if (SetProperty(ref _runState, value)) RaisePropertyChanged(nameof(Subtitle)); }
    }
    public string Subtitle => RunState == FlowNodeRunState.None ? ModeLabel : FlowRunStepViewModel.StateText(RunState);
    private readonly Action _changed;
    private readonly ActionCatalog? _catalog;
    public FlowNode Model { get; }
    public FlowActionDescriptor? Descriptor { get; private set; }
    public FlowPortViewModel Input { get; }
    public FlowPortViewModel Output { get; }
    public IReadOnlyList<FlowParameterViewModel> Parameters { get; private set; }
    public IReadOnlyList<KeyValuePair<string, string>> BoundaryActions { get; }
    public bool HasInput => Model.Kind != FlowNodeKind.Start;
    public bool HasOutput => Model.Kind != FlowNodeKind.End;
    public bool IsAction => Model.Kind == FlowNodeKind.Action;
    public bool IsBoundary => Model.Kind is FlowNodeKind.Start or FlowNodeKind.End;
    public bool IsMissing => Descriptor is null;
    public bool SupportsScript => IsBoundary || Descriptor?.SupportsScript == true;
    public string Description => IsMissing ? $"找不到 Action：{Model.GetActionId()}。配置已保留，请恢复程序集或重新选择处理。"
        : IsBoundary ? (Model.Kind == FlowNodeKind.Start ? "在后续步骤之前执行开始处理。" : "正常走到结束节点时执行；前序失败或停止时不执行。")
            + (Descriptor is null ? "可绑定 Action 或编写 C# 脚本。" : $"\n{Descriptor.Display}") : Descriptor?.Display ?? "";
    public string ExecutionHint => IsBoundary ? "内置逻辑默认执行 StartAction / EndAction，也可选择自定义 Action。C# 脚本会替代所选 Action。"
        : "选择脚本时，将跳过原 Action 的执行逻辑。";
    public FlowActionIcon Icon => Model.Kind switch
    {
        FlowNodeKind.Start => FlowActionIcon.Start, FlowNodeKind.End => FlowActionIcon.End,
        _ => FlowActionIcon.For(Descriptor)
    };
    public string IconToolTip => Icon.Warning is { } warning ? $"{Description}\n{warning}" : Description;
    public static IReadOnlyList<KeyValuePair<FlowExecutionMode, string>> Modes { get; } = new[]
    {
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.BuiltIn, "内置逻辑"),
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.Script, "C# 脚本")
    };
    public string ModeLabel => Mode == FlowExecutionMode.Script ? "C# 脚本"
        : IsBoundary ? Descriptor?.Name ?? (IsMissing ? "Action 缺失" : "未配置处理") : "内置逻辑";
    public FlowNodeViewModel(FlowNode model, FlowActionDescriptor? descriptor, Action changed, ActionCatalog? catalog = null)
    {
        Model = model; Descriptor = descriptor; _changed = changed; _catalog = catalog;
        Model.Parameters ??= new();
        Input = new(this, true); Output = new(this, false);
        Parameters = descriptor?.Parameters.Select(p => new FlowParameterViewModel(model, p, changed)).ToArray()
            ?? Array.Empty<FlowParameterViewModel>();
        var options = new List<KeyValuePair<string, string>>();
        var defaultId = model.Kind == FlowNodeKind.Start ? StartAction.Id : EndAction.Id;
        if (catalog is not null) options.AddRange(catalog.Actions.Where(a => !a.IsBoundary || a.Id == defaultId)
            .Select(a => new KeyValuePair<string, string>(a.Id, a.Name)));
        if (IsBoundary && options.All(o => o.Key != model.GetActionId()))
            options.Add(new(model.GetActionId(), descriptor?.Name ?? $"未找到：{model.GetActionId()}"));
        BoundaryActions = options;
    }
    public string BoundaryActionId
    {
        get => Model.GetActionId();
        set
        {
            if (!IsBoundary || value is null) return;
            if (string.IsNullOrWhiteSpace(value)) value = Model.Kind == FlowNodeKind.Start ? StartAction.Id : EndAction.Id;
            if (Model.GetActionId() == value) return;
            Model.ActionId = value;
            Descriptor = _catalog?.Find(value);
            Model.Parameters.Clear();
            if (Descriptor is not null)
                foreach (var parameter in Descriptor.Parameters) Model.Parameters[parameter.Key] = parameter.DefaultText;
            Parameters = Descriptor?.Parameters.Select(p => new FlowParameterViewModel(Model, p, _changed)).ToArray()
                ?? Array.Empty<FlowParameterViewModel>();
            foreach (var property in new[] { nameof(BoundaryActionId), nameof(Descriptor), nameof(Parameters), nameof(IsMissing),
                         nameof(Description), nameof(IconToolTip), nameof(ModeLabel), nameof(Subtitle) }) RaisePropertyChanged(property);
            _changed();
        }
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
            Model.Mode = value; RaisePropertyChanged(); RaisePropertyChanged(nameof(ModeLabel)); RaisePropertyChanged(nameof(Subtitle)); _changed();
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
    public FlowActionIcon Icon => FlowActionIcon.For(Descriptor);
    public string ToolTip => $"{Display}\n单击查看用法，指针模式下拖入画布添加。" + (Icon.Warning is { } warning ? $"\n{warning}" : "");
}
