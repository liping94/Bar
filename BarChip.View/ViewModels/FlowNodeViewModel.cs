using System.ComponentModel;
using System.Windows;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.View.Services;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class FlowParameterViewModel : BarChip.Share.Localization.LocalizedBindableBase, IDataErrorInfo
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
    [BarChip.Language.LocalizedProperty] public string Title => BarChip.Language.LangService.Instance.TranslateDisplay(Descriptor.Metadata.Title);
    /// <summary>
    /// 描述信息。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Description => BarChip.Language.LangService.Instance.TranslateDisplay(Descriptor.Metadata.Description);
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

/// <summary>
/// 初始化 FlowPortViewModel 实例。
/// </summary>
/// <param name="node">流程节点。</param>
/// <param name="isInput">是否为输入端口。</param>
public sealed class FlowPortViewModel(FlowNodeViewModel node, bool isInput) : BarChip.Share.Localization.LocalizedBindableBase
{
    private Point _anchor;
    private bool _connected;
    /// <summary>
    /// 流程节点。
    /// </summary>
    public FlowNodeViewModel Node { get; } = node;
    /// <summary>
    /// 是否输入值。
    /// </summary>
    public bool IsInput { get; } = isInput;
    /// <summary>
    /// 连接锚点。
    /// </summary>
    public Point Anchor { get => _anchor; set => SetProperty(ref _anchor, value); }
    /// <summary>
    /// 当前端口是否已连接到其他节点。
    /// </summary>
    public bool IsConnected { get => _connected; set => SetProperty(ref _connected, value); }
}

public sealed class FlowConnectionViewModel : BarChip.Share.Localization.LocalizedBindableBase
{
    private Point? _previewSource;
    private Point? _previewTarget;
    /// <summary>
    /// 连线的持久化配置。
    /// </summary>
    public FlowConnection Model { get; }
    /// <summary>
    /// 连线的起始端口。
    /// </summary>
    public FlowPortViewModel Source { get; private set; }
    /// <summary>
    /// 连线的目标端口。
    /// </summary>
    public FlowPortViewModel Target { get; private set; }
    /// <summary>
    /// 连线起点在画布中的位置。
    /// </summary>
    public Point SourceAnchor => _previewSource ?? Source.Anchor;
    /// <summary>
    /// 连线终点在画布中的位置。
    /// </summary>
    public Point TargetAnchor => _previewTarget ?? Target.Anchor;
    /// <summary>
    /// 初始化 FlowConnectionViewModel 实例。
    /// </summary>
    /// <param name="model">连线的持久化配置。</param>
    /// <param name="source">连线的起始端口。</param>
    /// <param name="target">连线的目标端口。</param>
    public FlowConnectionViewModel(FlowConnection model, FlowPortViewModel source, FlowPortViewModel target)
    {
        Model = model; Source = source; Target = target;
        ObserveAnchors();
    }
    /// <summary>
    /// 订阅连接两端节点的位置变化。
    /// </summary>
    private void ObserveAnchors()
    {
        PropertyChangedEventManager.AddHandler(Source, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        PropertyChangedEventManager.AddHandler(Target, AnchorChanged, nameof(FlowPortViewModel.Anchor));
    }
    /// <summary>
    /// 在连接锚点变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void AnchorChanged(object? sender, PropertyChangedEventArgs e)
    { RaisePropertyChanged(nameof(SourceAnchor)); RaisePropertyChanged(nameof(TargetAnchor)); }
    /// <summary>
    /// 设置连接端点。
    /// </summary>
    /// <param name="source">连线的起始端口。</param>
    /// <param name="target">连线的目标端口。</param>
    internal void SetEndpoints(FlowPortViewModel source, FlowPortViewModel target)
    {
        PropertyChangedEventManager.RemoveHandler(Source, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        PropertyChangedEventManager.RemoveHandler(Target, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        Source = source; Target = target; ObserveAnchors();
        RaisePropertyChanged(nameof(Source)); RaisePropertyChanged(nameof(Target)); ClearPreview();
    }
    /// <summary>
    /// 临时更新拖动中的连接端点。
    /// </summary>
    /// <param name="source">是否更新连线起点。</param>
    /// <param name="location">节点在画布中的位置。</param>
    internal void PreviewEndpoint(bool source, Point location)
    {
        if (source) _previewSource = location; else _previewTarget = location;
        AnchorChanged(null, new PropertyChangedEventArgs(null));
    }
    /// <summary>
    /// 清除预览数据。
    /// </summary>
    internal void ClearPreview()
    { _previewSource = _previewTarget = null; AnchorChanged(null, new PropertyChangedEventArgs(null)); }
}

public sealed class FlowNodeViewModel : BarChip.Share.Localization.LocalizedBindableBase
{
    private FlowNodeRunState _runState;
    /// <summary>
    /// 当前运行状态。
    /// </summary>
    public FlowNodeRunState RunState
    {
        get => _runState;
        set { if (SetProperty(ref _runState, value)) RaisePropertyChanged(nameof(Subtitle)); }
    }
    /// <summary>
    /// 副标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Subtitle => RunState == FlowNodeRunState.None ? ModeLabel : FlowRunStepViewModel.StateText(RunState);
    private readonly Action _changed;
    private readonly ActionCatalog? _catalog;
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    public FlowNode Model { get; }
    /// <summary>
    /// 类型或设备的元数据描述。
    /// </summary>
    public FlowActionDescriptor? Descriptor { get; private set; }
    /// <summary>
    /// 输入值。
    /// </summary>
    public FlowPortViewModel Input { get; }
    /// <summary>
    /// 输出值。
    /// </summary>
    public FlowPortViewModel Output { get; }
    /// <summary>
    /// 配置参数。
    /// </summary>
    public IReadOnlyList<FlowParameterViewModel> Parameters { get; private set; }
    /// <summary>
    /// 可用于开始或结束节点的动作。
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> BoundaryActions { get; }
    /// <summary>
    /// 是否具有输入值。
    /// </summary>
    public bool HasInput => Model.Kind != FlowNodeKind.Start;
    /// <summary>
    /// 是否具有输出值。
    /// </summary>
    public bool HasOutput => Model.Kind != FlowNodeKind.End;
    /// <summary>
    /// 是否流程动作。
    /// </summary>
    public bool IsAction => Model.Kind == FlowNodeKind.Action;
    /// <summary>
    /// 是否为开始或结束节点。
    /// </summary>
    public bool IsBoundary => Model.Kind is FlowNodeKind.Start or FlowNodeKind.End;
    /// <summary>
    /// 引用的对象是否缺失。
    /// </summary>
    public bool IsMissing => Descriptor is null;
    /// <summary>
    /// 是否支持脚本执行。
    /// </summary>
    public bool SupportsScript => IsBoundary || Descriptor?.SupportsScript == true;
    /// <summary>
    /// 描述信息。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Description => IsMissing ? BarChip.Language.LangService.Instance.Format("UiActionNotFound0ConfigurationIsRetainedRestoreThe", Model.GetActionId())
        : IsBoundary ? (Model.Kind == FlowNodeKind.Start ? BarChip.Language.LangService.Instance.GetValue("UiRunTheStartHandlerBeforeSubsequentSteps") : BarChip.Language.LangService.Instance.GetValue("UiRunsWhenTheEndNodeIsReachedNormallySkipped"))
            + (Descriptor is null ? BarChip.Language.LangService.Instance.GetValue("UiBindAnActionOrWriteACScript") : "\n" + BarChip.Language.LangService.Instance.TranslateDisplay(Descriptor.Display)) : BarChip.Language.LangService.Instance.TranslateDisplay(Descriptor?.Display) ?? "";
    /// <summary>
    /// 流程执行提示。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string ExecutionHint => IsBoundary ? BarChip.Language.LangService.Instance.GetValue("UiBuiltInLogicRunsStartActionEndActionByDefaultA")
        : BarChip.Language.LangService.Instance.GetValue("UiSelectingAScriptSkipsTheOriginalActionLogic");
    /// <summary>
    /// 图标资源。
    /// </summary>
    public FlowActionIcon Icon => Model.Kind switch
    {
        FlowNodeKind.Start => FlowActionIcon.Start, FlowNodeKind.End => FlowActionIcon.End,
        _ => FlowActionIcon.For(Descriptor)
    };
    /// <summary>
    /// 图标提示文字。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string IconToolTip => Icon.Warning is { } warning ? $"{Description}\n{warning}" : Description;
    /// <summary>
    /// 可选运行模式。
    /// </summary>
    public static IReadOnlyList<KeyValuePair<FlowExecutionMode, string>> Modes { get; } = new[]
    {
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.BuiltIn, BarChip.Language.LangService.Instance.GetValue("UiBuiltInLogic")),
        new KeyValuePair<FlowExecutionMode, string>(FlowExecutionMode.Script, BarChip.Language.LangService.Instance.GetValue("UiCScript"))
    };
    /// <summary>
    /// 执行或显示模式标签。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string ModeLabel => Mode == FlowExecutionMode.Script ? BarChip.Language.LangService.Instance.GetValue("UiCScript")
        : IsBoundary ? Descriptor?.Name ?? (IsMissing ? BarChip.Language.LangService.Instance.GetValue("UiMissingAction") : BarChip.Language.LangService.Instance.GetValue("UiNoHandlerConfigured")) : BarChip.Language.LangService.Instance.GetValue("UiBuiltInLogic");
    /// <summary>
    /// 初始化 FlowNodeViewModel 实例。
    /// </summary>
    /// <param name="model">型号或编辑模型。</param>
    /// <param name="descriptor">类型或设备的元数据描述。</param>
    /// <param name="changed">状态变化后的回调。</param>
    /// <param name="catalog">动作或配置目录。</param>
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
            options.Add(new(model.GetActionId(), descriptor?.Name ?? BarChip.Language.LangService.Instance.Format("UiNotFound0", model.GetActionId())));
        BoundaryActions = options;
    }
    /// <summary>
    /// 开始或结束节点所选的 Action 标识。
    /// </summary>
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
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name
    {
        get => Model.Name;
        set { if (Model.Name == value) return; Model.Name = value; RaisePropertyChanged(); _changed(); }
    }
    /// <summary>
    /// 节点在画布中的位置。
    /// </summary>
    public Point Location
    {
        get => new(Model.X, Model.Y);
        set
        {
            if (Location == value || !double.IsFinite(value.X) || !double.IsFinite(value.Y)) return;
            Model.X = value.X; Model.Y = value.Y; RaisePropertyChanged(); _changed();
        }
    }
    /// <summary>
    /// 执行或显示模式。
    /// </summary>
    public FlowExecutionMode Mode
    {
        get => Model.Mode;
        set
        {
            if (Model.Mode == value) return;
            Model.Mode = value; RaisePropertyChanged(); RaisePropertyChanged(nameof(ModeLabel)); RaisePropertyChanged(nameof(Subtitle)); _changed();
        }
    }
    /// <summary>
    /// 节点使用的 C# 脚本文本。
    /// </summary>
    public string Script
    {
        get => Model.Script;
        set { if (Model.Script == value) return; Model.Script = value; RaisePropertyChanged(); _changed(); }
    }
    /// <summary>
    /// 宽度。
    /// </summary>
    public double Width
    {
        get => double.IsFinite(Model.Width) ? Math.Clamp(Model.Width, 160, 720) : 192;
        set { if (!double.IsFinite(value)) return; value = Math.Clamp(value, 160, 720); if (Width == value) return; Model.Width = value; RaisePropertyChanged(); _changed(); }
    }
    /// <summary>
    /// 高度。
    /// </summary>
    public double Height
    {
        get => double.IsFinite(Model.Height) ? Math.Clamp(Model.Height, 76, 400) : 76;
        set { if (!double.IsFinite(value)) return; value = Math.Clamp(value, 76, 400); if (Height == value) return; Model.Height = value; RaisePropertyChanged(); _changed(); }
    }
}

/// <summary>
/// 初始化 FlowActionLibraryItem 实例。
/// </summary>
/// <param name="descriptor">类型或设备的元数据描述。</param>
public sealed class FlowActionLibraryItem(FlowActionDescriptor descriptor) : BarChip.Share.Localization.LocalizedBindableBase
{
    /// <summary>
    /// 类型或设备的元数据描述。
    /// </summary>
    public FlowActionDescriptor Descriptor { get; } = descriptor;
    /// <summary>
    /// 名称。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Name => BarChip.Language.LangService.Instance.TranslateDisplay(Descriptor.Name);
    /// <summary>
    /// 界面说明文字。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Display => BarChip.Language.LangService.Instance.TranslateDisplay(Descriptor.Display);
    /// <summary>
    /// 图标资源。
    /// </summary>
    public FlowActionIcon Icon => FlowActionIcon.For(Descriptor);
    /// <summary>
    /// 控件提示文字。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string ToolTip => BarChip.Language.LangService.Instance.Format("Ui0ClickForUsageDragOntoTheCanvasIn", Display) + (Icon.Warning is { } warning ? $"\n{warning}" : "");
}
